using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Threading;
using System.Collections.Generic;

record Limit(string Name,double Left,long Reset,long PeriodSeconds=0);
record Snapshot(long Time,Limit[] Rows);
class Limited(long seconds):Exception {public long Seconds=>seconds; }
static partial class Sources {
    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AIquota");
    public static string Claude => Path.Combine(Folder,"claude.json");
    public static Snapshot Parse(JsonNode data,bool claude){
        var rows=new List<Limit>();
        foreach(var key in claude ? new[]{"five_hour","seven_day"} : new[]{"primary","secondary"}){
            if(data[key] is not JsonNode n || n[claude?"used_percentage":"usedPercent"] is not JsonNode used) continue;
            var minutes=claude ? (key=="five_hour"?300:10080) : n["windowDurationMins"]?.GetValue<int>();
            var label=minutes switch {300=>"5시간",10080=>"주간",null=>key,_=>$"{minutes}분"};
            rows.Add(new(label,Math.Clamp(100-used.GetValue<double>(),0,100),n[claude?"resets_at":"resetsAt"]?.GetValue<long>()??0,(minutes??0)*60L));
        }
        if(rows.Count==0) throw new InvalidDataException();
        return new(Now,rows.ToArray());
    }
    public static async Task<Snapshot> Read(int index){
        if(index==0 || index==3) return await ReadWeb(index);
        bool codex=index==1;
        string file=LocateCli(codex);
        if(!codex)QuietAgyUpdate(file);
        var info=new ProcessStartInfo(file,codex?"app-server":"usage --json"){
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,CreateNoWindow=true,UseShellExecute=false,
            WorkingDirectory=Directory.Exists(Folder)?Folder:Environment.CurrentDirectory};
        // The usage process must not start agy's own detached updater. That child has no console,
        // so its `agy --version` probe allocates a visible one. The updater still runs above.
        if(!codex)foreach(DictionaryEntry entry in Environment.GetEnvironmentVariables())
            if(entry.Key is string key && entry.Value is string value)info.Environment[key]=value;
        if(!codex)info.Environment["AGY_CLI_DISABLE_AUTO_UPDATE"]="true";
        using var p=Process.Start(info)!;
        using var timeout=new CancellationTokenSource(15000);
        var token=timeout.Token;
        try{
            var errors=p.StandardError.ReadToEndAsync(token);
            if(!codex){
                var output=await p.StandardOutput.ReadToEndAsync(token);
                var error=(await errors).ToLowerInvariant();
                if(error.Contains("please sign in") || error.Contains("not logged in") || error.Contains("unauthenticated"))throw new LoginRequired();
                if(error.Contains("unknown command") || error.Contains("unknown flag"))throw new UnsupportedClient();
                if(string.IsNullOrWhiteSpace(output) && (error.Contains("too many requests") || error.Contains("resource_exhausted")))throw new Limited(60);
                if(string.IsNullOrWhiteSpace(output)) throw new InvalidDataException();
                return Antigravity(JsonNode.Parse(output)!);
            }
            var input=p.StandardInput;
            await input.WriteLineAsync("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"aiquota","version":"1.0"}}}""");
            while(await p.StandardOutput.ReadLineAsync(token) is string line){
                var msg=JsonNode.Parse(line)!;
                if(msg["error"] is JsonNode e){
                    string error=e.ToString().ToLowerInvariant();
                    if(error.Contains("429")||error.Contains("too many requests")){
                        long.TryParse(e["data"]?["retryAfterSeconds"]?.ToString(),out var delay);
                        throw new Limited(delay>0?delay:60);
                    }
                    if(error.Contains("auth")||error.Contains("login")) throw new LoginRequired();
                    throw new InvalidDataException();
                }
                if(msg["id"]?.ToString()=="1"){
                    await input.WriteLineAsync("""{"method":"initialized"}""");
                    await input.WriteLineAsync("""{"id":2,"method":"account/rateLimits/read"}""");
                }
                if(msg["id"]?.ToString()=="2") return Parse(msg["result"]!["rateLimits"]!,false);
            }
            throw new InvalidDataException();
        }finally{
            try{if(!p.HasExited)p.Kill(true);}catch(InvalidOperationException){}
        }
    }

    // agy starts --bg-updater detached. That process has no console, so its agy --version probe
    // allocates a visible one. A windowless console is inherited by the probe; a detached process is not.
    static long agyUpdateAt;
    static void QuietAgyUpdate(string file){
        if(Now<agyUpdateAt)return;
        var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var stamp=Path.Combine(home,".gemini","antigravity-cli","last_check.timestamp");
        if(File.Exists(stamp) && DateTime.UtcNow-File.GetLastWriteTimeUtc(stamp)<TimeSpan.FromMinutes(14))return;
        agyUpdateAt=Now+60;
        var gemini=Path.Combine(home,".gemini");
        try{
            using var updater=Process.Start(new ProcessStartInfo(file,"--bg-updater --app_data_dir=antigravity-cli --gemini_dir="+gemini){
                CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=home});
            if(updater==null)return;
            Directory.CreateDirectory(Path.GetDirectoryName(stamp)!);
            if(!File.Exists(stamp))File.WriteAllBytes(stamp,Array.Empty<byte>());
            File.SetLastWriteTimeUtc(stamp,DateTime.UtcNow);
        }catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException){}
    }
}

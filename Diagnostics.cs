using System;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Net.Http;
using System.Threading.Tasks;

enum ConnectionState {
    Unchecked, Checking, Connected, MissingCli, MissingProfile, SignIn, AccessDenied,
    Offline, ServerError, Timeout, RateLimited, Unsupported, LocalError, Unavailable
}
sealed class MissingProfile:Exception {}
sealed class UnsupportedClient:Exception {}

static partial class Sources {
    internal static readonly string[] ProviderIds={"claude","codex","antigravity","cursor"};
    internal static readonly string[] ProviderNames={"Claude Code","Codex","Antigravity","Cursor"};
    internal static readonly string[] SetupUrls={
        "https://code.claude.com/docs/en/setup",
        "https://developers.openai.com/codex/cli/",
        "https://antigravity.google/docs/cli-getting-started",
        "https://cursor.com/download"
    };
    internal static ConnectionState Diagnose(Exception e)=>e switch {
        MissingProfile=>ConnectionState.MissingProfile,
        LoginRequired=>ConnectionState.SignIn,
        Limited=>ConnectionState.RateLimited,
        UnauthorizedAccessException or Win32Exception{NativeErrorCode:5} or
            HttpRequestException{StatusCode:System.Net.HttpStatusCode.Forbidden}=>ConnectionState.AccessDenied,
        Win32Exception{NativeErrorCode:2 or 3} or FileNotFoundException=>ConnectionState.MissingCli,
        OperationCanceledException or TimeoutException=>ConnectionState.Timeout,
        HttpRequestException{StatusCode:null}=>ConnectionState.Offline,
        HttpRequestException=>ConnectionState.ServerError,
        UnsupportedClient or InvalidDataException or System.Text.Json.JsonException or
            FormatException or InvalidOperationException=>ConnectionState.Unsupported,
        IOException or Win32Exception or DllNotFoundException=>ConnectionState.LocalError,
        _=>ConnectionState.Unavailable
    };

    // Only execute native CLIs from known installations or absolute PATH entries.
    static string LocateCli(bool codex){
        var appData=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var home=Environment.GetEnvironmentVariable("USERPROFILE")??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dirs=new[]{Path.Combine(appData,"npm"),Path.Combine(home,".local","bin"),
            Path.Combine(local,codex?"codex":"agy","bin")}.Concat(
            (Environment.GetEnvironmentVariable("PATH")??"").Split(';').Select(d=>d.Trim().Trim('"')));
        foreach(var dir in dirs.Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase)){
            var file=Path.Combine(dir,codex?"codex.exe":"agy.exe");
            if(File.Exists(file))return file;
            if(!codex)continue;
            foreach(var sub in new[]{@"node_modules\@openai\codex\node_modules\@openai\codex-win32-x64",@"node_modules\@openai\codex"}){
                foreach(var folder in new[]{"bin","codex"}){
                    var exe=Path.Combine(dir,sub,@"vendor\x86_64-pc-windows-msvc",folder,"codex.exe");
                    if(File.Exists(exe))return exe;
                }
            }
        }
        throw new FileNotFoundException();
    }

    internal static bool DetectClient(int i){
        try{
            if(i==1 || i==2){LocateCli(i==1);return true;}
            string app=i==0?"claude":"cursor";
            var home=Environment.GetEnvironmentVariable("USERPROFILE")??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var dirs=new[]{
                Path.Combine(home,".local","bin"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","cursor"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Cursor")
            }.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(';').Select(d=>d.Trim().Trim('"')));
            return dirs.Where(Path.IsPathFullyQualified).Any(dir=>
                File.Exists(Path.Combine(dir,app+".exe")) || File.Exists(Path.Combine(dir,app+".cmd")));
        }catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException){return false;}
    }

    internal static string Report(int index,ConnectionState state)=>
        $"AIquota {typeof(Sources).Assembly.GetName().Version?.ToString(3)} | Windows {Environment.OSVersion.Version.Build} | {ProviderIds[index]} | {state}";

    internal static async Task<int> RunChecks(string[] args){
        if(args.Length>2 || args[0]!="--check"){
            Console.WriteLine("Usage: --check [claude|codex|antigravity|cursor]");
            return 2;
        }
        int selection=args.Length==1?-1:Array.FindIndex(ProviderIds,id=>id.Equals(args[1],StringComparison.OrdinalIgnoreCase));
        if(args.Length==2 && selection<0){
            Console.WriteLine("Unknown provider. Choose claude, codex, antigravity or cursor.");
            return 2;
        }
        var result=await Task.WhenAll(Enumerable.Range(0,4).Where(i=>selection<0||i==selection).Select(async i=>{
            try{await Read(i);return (i,state:ConnectionState.Connected);}
            catch(Exception e){return (i,state:Diagnose(e));}
        }));
        foreach(var entry in result)Console.WriteLine(Report(entry.i,entry.state));
        return result.All(r=>r.state==ConnectionState.Connected)?0:1;
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

class LoginRequired:Exception {}
static partial class Sources {
    static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=1024*1024
    };
    static long Reset(JsonNode? n){
        if(long.TryParse(n?.ToString(),out long epoch))return epoch>100000000000?epoch/1000:epoch;
        return DateTimeOffset.TryParse(n?.ToString(),out var date)?date.ToUnixTimeSeconds():0;
    }
    static Snapshot Result(List<Limit> rows)=>rows.Count==0?throw new InvalidDataException():new(Now,rows.ToArray());
    static Snapshot Antigravity(JsonNode root){
        var data=root["command"]?["data"]??root["data"]??root;
        var rows=new List<Limit>();
        foreach(var group in data["groups"]?.AsArray()??new JsonArray()){
            string name=group?["name"]?.ToString()??"";
            if(name.StartsWith("Gemini",StringComparison.OrdinalIgnoreCase))name="Gemini";
            else if(name.Contains("Claude")&&name.Contains("GPT"))name="Claude/GPT";
            foreach(var b in group?["buckets"]?.AsArray()??new JsonArray()){
                if(b==null)continue;
                var fraction=b["remaining_fraction"]??b["remainingFraction"];
                long reset=Reset(b["reset_time"]??b["resetTime"]);
                if(fraction==null)continue;
                var window=b["window"]?.ToString().ToLowerInvariant() switch{
                    "weekly" or "week" or "7d"=>"주간",
                    "5h" or "five_hour" or "five_hours" or "five-hour" or "session"=>"5h",
                    _=>b["window"]?.ToString()??b["name"]?.ToString()??""
                };
                rows.Add(new($"{name} {window}",Math.Clamp(fraction.GetValue<double>()*100,0,100),reset));
            }
        }
        return Result(rows);
    }
    static Snapshot WebSnapshot(int index,JsonNode root){
        var rows=new List<Limit>();
        if(index==0){
            foreach(var (key,label) in new[]{("five_hour","5시간"),("seven_day","주간")}){
                if(root[key] is JsonNode window && window["utilization"] is JsonNode used)
                    rows.Add(new(label,Math.Clamp(100-used.GetValue<double>(),0,100),Reset(window["resets_at"])));
            }
        }else return CursorSnapshot(root,null);
        return Result(rows);
    }

    static Snapshot CursorSnapshot(JsonNode? summary,JsonNode? sand){
        var rows=new List<Limit>();
        bool paid=sand?["includedLimitZero"] is JsonNode zero ? !zero.GetValue<bool>()
            : sand?["hasNonZeroIncludedLimit"]?.GetValue<bool>()==true;
        bool unified=sand?["isUnified"]?.GetValue<bool>()==true &&
            sand["billingBrand"]?.ToString()=="SAND_BILLING_BRAND_GROK";
        if((paid || Reset(sand?["sandTrialExpiresAt"])>Now) && sand?["usagePercent"] is JsonNode usage){
            rows.Add(new(unified?"통합 주간":paid?"Grok Bot":"Grok 체험",
                Math.Clamp(100-usage.GetValue<double>(),0,100),paid?Reset(sand["nextResetTimestampUtc"]):0));
            if(unified)return Result(rows);
        }
        if(summary?["individualUsage"]?["plan"] is JsonNode plan){
            long reset=Reset(summary["billingCycleEnd"]);
            long start=Reset(summary["billingCycleStart"]);
            long period=start>0 && reset>start?reset-start:0;
            int pos=0;
            foreach(var (key,label) in new[]{("totalPercentUsed","월간 전체"),("autoPercentUsed","Cursor"),("apiPercentUsed","외부 모델")}){
                if(plan[key] is JsonNode part)
                    rows.Insert(pos++,new(label,Math.Clamp(100-part.GetValue<double>(),0,100),reset,period));
            }
            if(pos==0 && plan["limit"]?.GetValue<double>() is double limit && limit>0 && plan["used"] is JsonNode used)
                rows.Insert(0,new("월간",Math.Clamp(100-100*used.GetValue<double>()/limit,0,100),reset,period));
        }
        return Result(rows);
    }

    static long sandRetry;
    static async Task<JsonNode?> ReadSand(string cookie){
        if(Now<sandRetry)return null;
        using var request=new HttpRequestMessage(HttpMethod.Post,"https://cursor.com/api/dashboard/get-sand-usage-status");
        request.Headers.Add("Cookie",cookie);
        request.Headers.Add("Origin","https://cursor.com");
        request.Headers.Referrer=new Uri("https://cursor.com/dashboard");
        request.Content=new StringContent("{}",System.Text.Encoding.UTF8,"application/json");
        try{
            var result=await Fetch(request);
            if(result is not JsonObject)return null;
            // Validate the optional response before merging it with monthly data.
            CursorSnapshot(null,result);
            return result;
        }catch(Limited e){sandRetry=Now+e.Seconds;}
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or LoginRequired
            or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or FormatException){}
        return null;
    }

    static async Task<Snapshot> ReadWeb(int index){
        if(index==0)return await ReadClaude();
        using var request=new HttpRequestMessage(HttpMethod.Get,"https://cursor.com/api/usage-summary");
        string cookie="WorkosCursorSessionToken="+await Task.Run(CursorSession);
        request.Headers.Add("Cookie",cookie);
        var extra=ReadSand(cookie);
        JsonNode? summary;
        try{summary=await Fetch(request);}
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException){
            var partial=await extra;
            if(partial==null)throw;
            return CursorSnapshot(null,partial);
        }
        return CursorSnapshot(summary,await extra);
    }
    // Claude Code keeps a short access token and a longer login. Renew the access token before it expires,
    // under the same directory locks Claude Code uses, and write both new tokens back before querying usage.
    static async Task<Snapshot> ReadClaude(){
        var (access,renewed)=await ClaudeBearer(false);
        try{return WebSnapshot(0,await Fetch(ClaudeUsage(access)));}
        catch(LoginRequired) when(!renewed){
            (access,_)=await ClaudeBearer(true);
            return WebSnapshot(0,await Fetch(ClaudeUsage(access)));
        }
    }
    static HttpRequestMessage ClaudeUsage(string access){
        var request=new HttpRequestMessage(HttpMethod.Get,"https://api.anthropic.com/api/oauth/usage");
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);
        request.Headers.Add("anthropic-beta","oauth-2025-04-20");
        return request;
    }
    static string ClaudeConfigDir()=>Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")??
        Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE")??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".claude");
    static async Task<(string Access,bool Renewed)> ClaudeBearer(bool force){
        var dir=ClaudeConfigDir();
        var path=Path.Combine(dir,".credentials.json");
        if(!File.Exists(path))throw new MissingProfile();
        var (access,_,expires)=ReadOauth(JsonNode.Parse(await File.ReadAllTextAsync(path)) as JsonObject);
        if(!force && AccessCurrent(access,expires,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))return (access,false);
        using var held=await HoldClaudeRefresh(dir);
        var root=JsonNode.Parse(await File.ReadAllTextAsync(path)) as JsonObject;
        var (latest,refresh,latestExpires)=ReadOauth(root);
        long nowMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if(latest!=access && AccessCurrent(latest,latestExpires,nowMs))return (latest,true);
        if(!force && AccessCurrent(latest,latestExpires,nowMs))return (latest,false);
        if(string.IsNullOrWhiteSpace(refresh))throw new LoginRequired();
        var granted=await PostClaudeRefresh(refresh);
        var storage=await HoldStorage(dir);
        try{return (StoreClaudeRefresh(path,refresh,granted.Access,granted.Refresh,granted.ExpiresMs,granted.Scopes),true);}
        finally{storage?.Dispose();}
    }
    internal static bool AccessCurrent(string? access,long expiresAtMs,long nowMs)=>
        !string.IsNullOrWhiteSpace(access) && (expiresAtMs<=0 || expiresAtMs>nowMs+300_000);
    static (string Access,string Refresh,long Expires) ReadOauth(JsonObject? root){
        if(root?["claudeAiOauth"] is not JsonObject oauth)return ("","",0);
        return (oauth["accessToken"]?.GetValue<string>()??"",oauth["refreshToken"]?.GetValue<string>()??"",LongOf(oauth["expiresAt"]));
    }
    static long LongOf(JsonNode? node){
        if(node==null)return 0;
        try{return node.GetValue<long>();}
        catch(Exception e) when(e is InvalidOperationException or FormatException){
            try{return (long)node.GetValue<double>();}catch(Exception ex) when(ex is InvalidOperationException or FormatException){return 0;}
        }
    }
    static async Task<(string Access,string Refresh,long ExpiresMs,string[]? Scopes)> PostClaudeRefresh(string refresh){
        var body=new JsonObject{["grant_type"]="refresh_token",["refresh_token"]=refresh,["client_id"]="9d1c250a-e61b-44d9-88ed-5944d1962f5e"};
        foreach(var url in new[]{"https://platform.claude.com/v1/oauth/token","https://console.anthropic.com/v1/oauth/token"}){
            using var request=new HttpRequestMessage(HttpMethod.Post,url);
            request.Headers.TryAddWithoutValidation("User-Agent","axios/1.7.9");
            var content=new StringContent(body.ToJsonString(),Encoding.UTF8);
            content.Headers.ContentType=new MediaTypeHeaderValue("application/json");
            request.Content=content;
            using var response=await http.SendAsync(request);
            int status=(int)response.StatusCode;
            if(status is 404 or 410 or 301 or 302 or 303 or 307 or 308)continue;
            if(status==401)throw new LoginRequired();
            if(status==400){
                var text=await response.Content.ReadAsStringAsync();
                if(text.Contains("invalid_grant",StringComparison.Ordinal))throw new LoginRequired();
                throw new InvalidDataException();
            }
            if(status==429){
                var retry=response.Headers.RetryAfter;
                var seconds=retry?.Delta?.TotalSeconds??(retry?.Date-DateTimeOffset.UtcNow)?.TotalSeconds??60;
                throw new Limited(Math.Max(1,(long)Math.Ceiling(seconds)));
            }
            response.EnsureSuccessStatusCode();
            var granted=JsonNode.Parse(await response.Content.ReadAsStringAsync()) as JsonObject ?? throw new InvalidDataException();
            var access=granted["access_token"]?.GetValue<string>();
            if(string.IsNullOrWhiteSpace(access))throw new LoginRequired();
            var next=granted["refresh_token"]?.GetValue<string>();
            if(string.IsNullOrWhiteSpace(next))next=refresh;
            long life=LongOf(granted["expires_in"]);
            if(life<=0 || life>10L*365*86400)life=3600;
            var scope=granted["scope"]?.GetValue<string>();
            var scopes=string.IsNullOrWhiteSpace(scope)?null:scope.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            return (access,next,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()+life*1000,scopes);
        }
        throw new HttpRequestException();
    }
    internal static string StoreClaudeRefresh(string path,string postedRefresh,string access,string refresh,long expiresAtMs,string[]? scopes){
        var root=JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new InvalidDataException();
        if(root["claudeAiOauth"] is not JsonObject oauth)throw new LoginRequired();
        var stored=oauth["refreshToken"]?.GetValue<string>()??"";
        var current=oauth["accessToken"]?.GetValue<string>()??"";
        if(stored!=postedRefresh){
            if(string.IsNullOrWhiteSpace(current))throw new LoginRequired();
            return current;
        }
        oauth["accessToken"]=access;
        oauth["refreshToken"]=refresh;
        oauth["expiresAt"]=expiresAtMs;
        if(scopes!=null){
            var list=new JsonArray();
            foreach(var scope in scopes)list.Add(scope);
            oauth["scopes"]=list;
        }
        var temp=path+"."+Environment.ProcessId+".tmp";
        File.WriteAllText(temp,root.ToJsonString(new JsonSerializerOptions{WriteIndented=true})+Environment.NewLine);
        File.Move(temp,path,true);
        return access;
    }
    static async Task<IDisposable> HoldClaudeRefresh(string dir){
        var primaryPath=Path.Combine(dir,".oauth_refresh.lock");
        var legacyPath=RealDir(dir)+".lock";
        for(int attempt=0;attempt<5;attempt++){
            var primary=TryHold(primaryPath,60_000);
            if(primary==null){await Task.Delay(1000+attempt*200);continue;}
            var legacy=TryHold(legacyPath,60_000);
            if(legacy!=null)return new HeldDirs(primary,legacy);
            primary.Dispose();
            await Task.Delay(1000+attempt*200);
        }
        throw new IOException();
    }
    static async Task<IDisposable?> HoldStorage(string dir){
        var path=Path.Combine(dir,".storage-write.lock");
        for(int attempt=0;attempt<6;attempt++){
            var held=TryHold(path,15_000);
            if(held!=null)return held;
            await Task.Delay(150);
        }
        return null;
    }
    static HeldDir? TryHold(string path,int staleMs){
        if(CreateDirectoryW(path,IntPtr.Zero)){
            try{Directory.SetLastWriteTimeUtc(path,DateTime.UtcNow);}catch(IOException){}
            return new HeldDir(path);
        }
        if(Marshal.GetLastWin32Error()!=183)throw new IOException();
        DateTime stamp;
        try{stamp=Directory.GetLastWriteTimeUtc(path);}catch(IOException){return null;}
        if(DateTime.UtcNow-stamp<=TimeSpan.FromMilliseconds(staleMs))return null;
        try{Directory.Delete(path);}catch(IOException){return null;}
        if(!CreateDirectoryW(path,IntPtr.Zero))return null;
        try{Directory.SetLastWriteTimeUtc(path,DateTime.UtcNow);}catch(IOException){}
        return new HeldDir(path);
    }
    static string RealDir(string dir){
        try{var target=new DirectoryInfo(dir).ResolveLinkTarget(true);if(target!=null)return target.FullName;}
        catch(IOException){}
        return Path.GetFullPath(dir);
    }
    sealed class HeldDir:IDisposable{
        readonly string path;
        public HeldDir(string path)=>this.path=path;
        public void Dispose(){try{Directory.Delete(path);}catch(IOException){}}
    }
    sealed class HeldDirs:IDisposable{
        readonly HeldDir primary,legacy;
        public HeldDirs(HeldDir primary,HeldDir legacy){this.primary=primary;this.legacy=legacy;}
        public void Dispose(){legacy.Dispose();primary.Dispose();}
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,EntryPoint="CreateDirectoryW")]
    static extern bool CreateDirectoryW(string path,IntPtr security);
    static async Task<JsonNode> Fetch(HttpRequestMessage request){
        using var response=await http.SendAsync(request);
        if((int)response.StatusCode is 401 or 301 or 302 or 303 or 307 or 308)throw new LoginRequired();
        if((int)response.StatusCode==429){
            var retry=response.Headers.RetryAfter;
            var seconds=retry?.Delta?.TotalSeconds??(retry?.Date-DateTimeOffset.UtcNow)?.TotalSeconds??60;
            throw new Limited(Math.Max(1,(long)Math.Ceiling(seconds)));
        }
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())??throw new InvalidDataException();
    }

    // Windows SQLite, read-only connection. Never copy the state database.
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string file,out IntPtr db,int flags,IntPtr vfs);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_prepare_v2(IntPtr db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,int length,out IntPtr stmt,IntPtr tail);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr sqlite3_column_text(IntPtr stmt,int col);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr db);
    static string CursorSession(){
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Cursor");
        var file=Path.Combine(root,@"User\globalStorage\state.vscdb");
        if(!File.Exists(file))throw new MissingProfile();
        var rows=ReadItems(file,"cursorAuth/accessToken","cursorAuth/cachedScopedProfile");
        if(!rows.TryGetValue("cursorAuth/accessToken",out var token) || string.IsNullOrWhiteSpace(token))throw new LoginRequired();
        rows.TryGetValue("cursorAuth/cachedScopedProfile",out var profile);
        return CursorCookie(token,profile,Path.Combine(root,"Local State"));
    }
    // A JWT still carries the account id. Cursor 3.x also stores an opaque token, and when
    // encryption at rest is on the cell is cursor-safe-storage:v1: plus a Chromium v10 blob.
    internal static string CursorCookie(string token,string? profile,string? localState=null){
        token=UnsealCursor(token.Trim().Trim('"'),localState).Trim().Trim('"');
        string? sub=null;
        var parts=token.Split('.');
        if(parts.Length==3){
            try{
                var body=parts[1].Replace('-','+').Replace('_','/');
                sub=JsonNode.Parse(Convert.FromBase64String(body.PadRight((body.Length+3)/4*4,'=')))?["sub"]?.ToString();
            }catch(Exception e) when(e is FormatException or System.Text.Json.JsonException or InvalidOperationException){}
        }
        if(string.IsNullOrWhiteSpace(sub) && !string.IsNullOrWhiteSpace(profile))
            try{sub=JsonNode.Parse(profile)?["authId"]?.ToString();}catch(System.Text.Json.JsonException){}
        bool jwt=parts.Length==3 && !string.IsNullOrWhiteSpace(sub);
        if(!jwt && (string.IsNullOrWhiteSpace(sub) || sub.IndexOf('|')<0))throw new LoginRequired();
        var id=sub!.Split('|')[^1];
        if(string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(token))throw new LoginRequired();
        return Uri.EscapeDataString(id+"::"+token);
    }
    static string UnsealCursor(string token,string? localState){
        const string prefix="cursor-safe-storage:v1:";
        if(!token.StartsWith(prefix,StringComparison.Ordinal))return token;
        if(string.IsNullOrWhiteSpace(localState) || !File.Exists(localState))throw new IOException();
        var blob=Convert.FromBase64String(token[prefix.Length..]);
        if(blob.Length<3+12+16 || blob[0]!='v' || blob[1]!='1' || blob[2]!='0')throw new InvalidDataException();
        var node=JsonNode.Parse(File.ReadAllText(localState))?["os_crypt"]?["encrypted_key"]?.ToString() ?? throw new InvalidDataException();
        var wrapped=Convert.FromBase64String(node);
        if(wrapped.Length<6 || Encoding.ASCII.GetString(wrapped,0,5)!="DPAPI")throw new InvalidDataException();
        var key=Unprotect(wrapped.AsSpan(5).ToArray());
        if(key.Length!=32)throw new IOException();
        var plain=new byte[blob.Length-3-12-16];
        try{
            using var aes=new AesGcm(key,16);
            aes.Decrypt(blob.AsSpan(3,12),blob.AsSpan(15,plain.Length),blob.AsSpan(blob.Length-16,16),plain);
        }catch(CryptographicException){throw new IOException();}
        return Encoding.UTF8.GetString(plain);
    }
    static byte[] Unprotect(byte[] data){
        var input=new DataBlob{cbData=data.Length,pbData=Marshal.AllocHGlobal(data.Length)};
        var output=new DataBlob();
        try{
            Marshal.Copy(data,0,input.pbData,data.Length);
            if(!CryptUnprotectData(ref input,0,0,0,0,0,ref output))throw new IOException();
            var plain=new byte[output.cbData];
            Marshal.Copy(output.pbData,plain,0,output.cbData);
            return plain;
        }finally{
            if(input.pbData!=0)Marshal.FreeHGlobal(input.pbData);
            if(output.pbData!=0)LocalFree(output.pbData);
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct DataBlob{public int cbData; public IntPtr pbData;}
    [DllImport("crypt32.dll",SetLastError=true)]
    static extern bool CryptUnprotectData(ref DataBlob input,IntPtr desc,IntPtr entropy,IntPtr reserved,IntPtr prompt,int flags,ref DataBlob output);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr memory);
    static Dictionary<string,string> ReadItems(string file,params string[] keys){
        IntPtr db=0,stmt=0;
        var found=new Dictionary<string,string>();
        try{
            var list=string.Join(",",keys.Select(key=>"'"+key.Replace("'","")+"'"));
            if(sqlite3_open_v2(file,out db,1,0)!=0 ||
               sqlite3_prepare_v2(db,"SELECT key, value FROM ItemTable WHERE key IN ("+list+")",-1,out stmt,0)!=0)throw new IOException();
            while(true){
                int result=sqlite3_step(stmt);
                if(result==101)return found;
                if(result!=100)throw new IOException();
                var key=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,0));
                var value=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,1));
                if(key!=null && value!=null)found[key]=value;
            }
        }finally{
            if(stmt!=0)sqlite3_finalize(stmt);
            if(db!=0)sqlite3_close(db);
        }
    }
}


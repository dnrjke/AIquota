using System;
using System.IO;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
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
        bool claude=index==0;
        using var request=new HttpRequestMessage(HttpMethod.Get,claude?
            "https://api.anthropic.com/api/oauth/usage":"https://cursor.com/api/usage-summary");
        if(claude){
            string dir=Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")??
                Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE")??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".claude");
            var path=Path.Combine(dir,".credentials.json");
            if(!File.Exists(path))throw new MissingProfile();
            var access=JsonNode.Parse(await File.ReadAllTextAsync(path))?["claudeAiOauth"]?["accessToken"]?.GetValue<string>();
            if(string.IsNullOrWhiteSpace(access))throw new LoginRequired();
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);
            request.Headers.Add("anthropic-beta","oauth-2025-04-20");
            return WebSnapshot(index,await Fetch(request));
        }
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
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Cursor\User\globalStorage\state.vscdb");
        if(!File.Exists(file))throw new MissingProfile();
        IntPtr db=0,stmt=0;
        try{
            if(sqlite3_open_v2(file,out db,1,0)!=0 ||
               sqlite3_prepare_v2(db,"SELECT value FROM ItemTable WHERE key='cursorAuth/accessToken'",-1,out stmt,0)!=0)throw new IOException();
            int result=sqlite3_step(stmt);
            if(result==101)throw new LoginRequired();
            if(result!=100)throw new IOException();
            var jwt=Marshal.PtrToStringUTF8(sqlite3_column_text(stmt,0))?.Trim('"')??"";
            var parts=jwt.Split('.');
            if(parts.Length!=3)throw new LoginRequired();
            var body=parts[1].Replace('-','+').Replace('_','/');
            var payload=JsonNode.Parse(Convert.FromBase64String(body.PadRight((body.Length+3)/4*4,'=')));
            var id=payload?["sub"]?.ToString().Split('|')[^1];
            if(string.IsNullOrWhiteSpace(id))throw new LoginRequired();
            return Uri.EscapeDataString(id+"::"+jwt);
        }finally{
            if(stmt!=0)sqlite3_finalize(stmt);
            if(db!=0)sqlite3_close(db);
        }
    }
}


using System.IO;
using System.Text.Json.Nodes;
static partial class Sources {
    public static void CheckProviders(){
        var claude=WebSnapshot(0,JsonNode.Parse("""{"five_hour":{"utilization":24,"resets_at":"2026-01-01T00:00:00Z"},"seven_day":{"utilization":100}}""")!);
        var cursor=WebSnapshot(3,JsonNode.Parse("""{"individualUsage":{"plan":{"totalPercentUsed":45.5}},"billingCycleEnd":"2026-01-01T00:00:00Z"}""")!);
        var agy=Antigravity(JsonNode.Parse("""{"command":{"data":{"groups":[{"name":"Gemini Models","buckets":[{"window":"weekly","remaining_fraction":0.25,"reset_time":"2026-01-01T00:00:00Z"},{"window":"5h","remaining_fraction":0}]}]}}}""")!);
        if(claude.Rows[0].Left!=76 || claude.Rows[1].Left!=0 || cursor.Rows[0].Left!=54.5 ||
           agy.Rows[0].Left!=25 || agy.Rows[1].Left!=0)throw new InvalidDataException();
        foreach(var sample in new[]{claude,cursor,agy})
            if(sample.Rows[0].Reset!=1767225600)throw new InvalidDataException();
        var monthly=JsonNode.Parse("""{"individualUsage":{"plan":{"totalPercentUsed":15,"autoPercentUsed":25,"apiPercentUsed":50}},"billingCycleEnd":"2026-01-01T00:00:00Z"}""");
        var sand=JsonNode.Parse("""{"includedLimitZero":false,"usagePercent":100,"nextResetTimestampUtc":"2026-01-02T00:00:00Z"}""")!;
        var lanes=CursorSnapshot(monthly,sand).Rows;
        if(lanes.Length!=4 || lanes[0].Left!=85 || lanes[1].Left!=75 || lanes[2].Left!=50 ||
           lanes[3].Left!=0 || lanes[3].Reset!=1767312000)throw new InvalidDataException();
        sand["isUnified"]=true;
        sand["billingBrand"]="SAND_BILLING_BRAND_GROK";
        if(CursorSnapshot(monthly,sand).Rows.Length!=1)throw new InvalidDataException();
        sand["isUnified"]=false;
        sand["includedLimitZero"]=true;
        sand["hasNonZeroIncludedLimit"]=true;
        sand["sandTrialExpiresAt"]=Now-1;
        if(CursorSnapshot(monthly,sand).Rows.Length!=3)throw new InvalidDataException();
        sand["sandTrialExpiresAt"]=Now+1000;
        if(CursorSnapshot(monthly,sand).Rows[3].Reset!=0)throw new InvalidDataException();
        string jwt=FakeJwt("auth0|user_1");
        if(CursorCookie(jwt,null)!=System.Uri.EscapeDataString("user_1::"+jwt))throw new InvalidDataException("Cursor JWT");
        if(CursorCookie("curs_opaque","""{"authId":"google-oauth2|user_2"}""")!=System.Uri.EscapeDataString("user_2::curs_opaque"))
            throw new InvalidDataException("Cursor opaque");
        try{CursorCookie("plain","""{"authId":"no-pipe"}""");throw new InvalidDataException("Cursor sign-in");}
        catch(LoginRequired){}
        try{CursorCookie("cursor-safe-storage:v1:not-valid",null);throw new InvalidDataException("Cursor seal");}
        catch(IOException){}
        long nowMs=1_000_000_000_000;
        if(!AccessCurrent("token",nowMs+300_001,nowMs) || AccessCurrent("token",nowMs+300_000,nowMs) ||
           AccessCurrent("",nowMs+999_999,nowMs) || !AccessCurrent("token",0,nowMs))
            throw new InvalidDataException("Claude access lifetime");
        var cred=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"aiquota-claude-"+System.Guid.NewGuid().ToString("N")+".json");
        try{
            System.IO.File.WriteAllText(cred,"""{"mcpOAuth":{"keep":1},"claudeAiOauth":{"accessToken":"old","refreshToken":"posted","expiresAt":1,"subscriptionType":"pro"}}""");
            if(StoreClaudeRefresh(cred,"posted","new-access","new-refresh",999,new[]{"user:inference"})!="new-access")
                throw new InvalidDataException("Claude refresh write");
            var saved=JsonNode.Parse(System.IO.File.ReadAllText(cred))!;
            if(saved["mcpOAuth"]?["keep"]?.GetValue<int>()!=1 || saved["claudeAiOauth"]?["subscriptionType"]?.GetValue<string>()!="pro" ||
               saved["claudeAiOauth"]?["refreshToken"]?.GetValue<string>()!="new-refresh" || saved["claudeAiOauth"]?["expiresAt"]?.GetValue<long>()!=999 ||
               saved["claudeAiOauth"]?["scopes"]?[0]?.GetValue<string>()!="user:inference")
                throw new InvalidDataException("Claude refresh write");
            if(StoreClaudeRefresh(cred,"posted","other","other-refresh",1000,null)!="new-access")
                throw new InvalidDataException("Claude refresh keeps a newer login");
            saved=JsonNode.Parse(System.IO.File.ReadAllText(cred))!;
            if(saved["claudeAiOauth"]?["refreshToken"]?.GetValue<string>()!="new-refresh")
                throw new InvalidDataException("Claude refresh keeps a newer login");
        }finally{if(System.IO.File.Exists(cred))System.IO.File.Delete(cred);}
        System.Console.WriteLine("Provider fixtures OK");
    }
    static string FakeJwt(string sub){
        static string B64(string text){
            var raw=System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text)).TrimEnd('=');
            return raw.Replace('+','-').Replace('/','_');
        }
        return B64("""{"alg":"none"}""")+"."+B64("{\"sub\":\""+sub+"\"}")+".sig";
    }
}


partial class PanelWindow {
    static void CheckInteraction(){
        var screens=new[]{new System.Windows.Rect(0,0,1920,1040),new System.Windows.Rect(-1280,0,1280,960)};
        foreach(var panel in new[]{new System.Windows.Rect(0,0,156,210),new System.Windows.Rect(1919,0,156,210),
            new System.Windows.Rect(-80,50,156,210),new System.Windows.Rect(-1300,900,156,210)})
            if(RecoveryOffset(panel,screens)!=default)throw new InvalidDataException("Unexpected edge snap");
        if(RecoveryOffset(new System.Windows.Rect(1920,1040,156,210),screens)!=new System.Windows.Vector(-164,-218) ||
           RecoveryOffset(new System.Windows.Rect(-1500,200,156,210),screens)!=new System.Windows.Vector(228,0))
            throw new InvalidDataException("Offscreen recovery");
        var mixed=new[]{
            new MonitorArea{Left=-2240,Top=-795,Right=0,Bottom=605,Dpi=192},
            new MonitorArea{Left=0,Top=0,Right=1366,Bottom=768,Dpi=96}};
        if(ScaleForDip(-200,-13,mixed)!=2 || ScaleAt(-400,-26,mixed)!=2)
            throw new InvalidDataException("Physical position on the scaled display");
        if(ScaleForDip(80,80,mixed)!=1 || ScaleAt(80,80,mixed)!=1)
            throw new InvalidDataException("Primary position");
        var tied=new[]{
            new MonitorArea{Left=0,Top=0,Right=1366,Bottom=768,Dpi=96},
            new MonitorArea{Left=1366,Top=0,Right=3000,Bottom=1080,Dpi=192}};
        if(ScaleForDip(1000,100,tied)!=2)throw new InvalidDataException("Scaled display should win an ambiguous restore");
        var app=new System.Windows.Application();
        var release=new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        int calls=0;
        int ui=System.Environment.CurrentManagedThreadId;
        int wrongThread=0;
        var w=new PanelWindow(true,async i=>{
            if(System.Environment.CurrentManagedThreadId==ui)System.Threading.Interlocked.Increment(ref wrongThread);
            System.Threading.Interlocked.Increment(ref calls);
            await release.Task;
            return new Snapshot(1234567890,new[]{new Limit("test",42,0)});
        }){Opacity=0,ShowActivated=false};
        w.Loaded+=async (_,_)=>{
            try{
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            w.CheckShell();
            var area=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(w).Handle).WorkingArea;
            var scale=System.Windows.Media.VisualTreeHelper.GetDpi(w);
            var pos=w.frame.PointToScreen(new System.Windows.Point());
            w.Left+=(area.Left-pos.X)/scale.DpiScaleX;
            w.Top+=(area.Top-pos.Y)/scale.DpiScaleY;
            w.Fit();
            pos=w.frame.PointToScreen(new System.Windows.Point());
            if(System.Math.Abs(pos.X-area.Left)>1 || System.Math.Abs(pos.Y-area.Top)>1)
                throw new InvalidDataException("Shadow margin affected placement");
            if(w.cfg.Mode!=LayoutMode.Quiet || !w.cfg.Headless || w.refresh.IsVisible)
                throw new InvalidDataException("First launch defaults");
            var saved=System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Mode":0,"Headless":false}""",json)!;
            if(saved.Mode!=LayoutMode.Detail || saved.Headless)throw new InvalidDataException("Saved layout");
            foreach(var code in Codes){
                var picker=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<System.Windows.Controls.MenuItem>(w.ContextMenu.Items),m=>m.Tag as string=="language");
                var option=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<System.Windows.Controls.MenuItem>(picker.Items),m=>m.Language.IetfLanguageTag==code.ToLowerInvariant());
                option.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent,option));
                var roundTrip=System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(w.cfg,json),json)!;
                if(roundTrip.Language!=code || w.tray.ContextMenuStrip!.Items[2].Text!=w.Tr("시작 프로그램") ||
                    w.tray.ContextMenuStrip.Items[3].Text!=w.Tr("종료") || w.cfg.Mode!=LayoutMode.Quiet)
                    throw new InvalidDataException("Language switch: "+code);
                for(int index=0;index<4;index++){
                    if(w.Tr("setup"+index)=="setup"+index)throw new InvalidDataException("Setup text");
                }
                foreach(var state in System.Enum.GetValues<ConnectionState>()){
                    if(!Strings.ContainsKey(StateKey(state)))throw new InvalidDataException("Missing state label");
                }
                w.Format("시간 형식",12,23);
                w.Format("대기 형식",45);
                w.Reading(0,w.cfg.Cache[0]!.Rows[0]);
            }
            w.SetLanguage("en");
            w.cfg.Headless=false;
            w.cfg.Mode=LayoutMode.Compact;
            var cursor=w.cfg.Cache[3]!.Rows;
            var compact=System.Linq.Enumerable.Single(w.Lanes(3,cursor));
            if(compact.Bars.Length!=2 || compact.Bars[0].Name!="Cursor" || compact.Bars[1].Name!="외부 모델" || compact.Divider!=null)throw new InvalidDataException("Cursor compact");
            w.LayoutPanel();
            w.cfg.Mode=LayoutMode.Divider;
            if(System.Linq.Enumerable.Single(w.Lanes(3,cursor)).Divider?.Name!="월간 전체")throw new InvalidDataException("Monthly divider");
            foreach(var model in w.Lanes(2,w.cfg.Cache[2]!.Rows))
                if(model.Bars.Length!=1 || model.Divider==null)throw new InvalidDataException("Model divider");
            var weekly=System.Linq.Enumerable.Single(w.Lanes(2,new[]{new Limit("Gemini 주간",40,Sources.Now+7200)}));
            if(weekly.Bars.Length!=0 || weekly.Divider?.Left!=40)throw new InvalidDataException("Weekly only");
            w.cfg.Mode=LayoutMode.ResetBars;
            w.LayoutPanel();
            if(w.resetBars[0].Count!=2 || w.clocks[2].Count!=4 || w.resetBars[3].Count!=2)
                throw new InvalidDataException("Reset tracks");
            var timer=w.resetBars[0][0].Fill;
            if(timer.Width<47 || timer.Width>49 || w.clocks[0][0].Label.Text.Contains("%"))
                throw new InvalidDataException("Reset time");
            w.cfg.Mode=LayoutMode.Quiet;
            w.LayoutPanel();
            for(int i=0;i<4;i++)
                if(w.clocks[i].Count!=0 || w.resetBars[i].Count==0)throw new InvalidDataException("Quiet labels");
            if(System.Math.Abs(w.resetBars[0][0].Fill.Width+timer.Width-TrackWidth)>.1)
                throw new InvalidDataException("Quiet progress direction");
            w.cfg.Mode=LayoutMode.Divider;
            w.Reload();
            w.cfg.Wide=true;
            w.LayoutPanel();
            if(!w.busy || !w.dots.IsVisible || w.arrow.IsVisible)throw new InvalidDataException("Loading state");
            double full=w.ActualHeight;
            w.cfg.Headless=true;
            w.LayoutPanel();
            if(w.refresh.IsVisible || w.ActualHeight>=full || !w.groups.IsVisible)throw new InvalidDataException("Headless layout");
            w.CheckPanelEdges();
            var controls=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<System.Windows.Controls.StackPanel>(
                System.Linq.Enumerable.Select(System.Linq.Enumerable.OfType<System.Windows.Controls.MenuItem>(w.ContextMenu.Items),m=>m.Header)));
            var alpha=(System.Windows.Controls.Slider)controls[0].Children[1];
            var ui=(System.Windows.Controls.Slider)controls[1].Children[1];
            alpha.Value=40;
            if(w.frame.Opacity!=.4 || w.panelFill.Opacity!=1)throw new InvalidDataException("Panel opacity");
            async System.Threading.Tasks.Task RightClick(System.Windows.UIElement target){
                var click=new System.Windows.Input.MouseButtonEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice,System.Environment.TickCount,System.Windows.Input.MouseButton.Right){
                    RoutedEvent=System.Windows.Input.Mouse.PreviewMouseUpEvent,Handled=true};
                target.RaiseEvent(click);
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                if(!w.ContextMenu.IsOpen)throw new InvalidDataException("Panel context menu");
            }
            await RightClick(w.groups.Children[0]);
            w.ContextMenu.UpdateLayout();
            var more=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<System.Windows.Controls.MenuItem>(w.ContextMenu.Items),item=>item.HasItems && item.Tag==null);
            more.IsSubmenuOpen=true;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if(more.Items.Count!=4 || !((System.Windows.Controls.MenuItem)more.Items[0]).IsVisible)
                throw new InvalidDataException("Layout submenu");
            more.IsSubmenuOpen=false;
            var badge=(System.Windows.Controls.Primitives.ToggleButton)controls[0].Children[3];
            var peer=(System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(badge);
            peer.Toggle();
            alpha.Value=65;
            ui.Value=80;
            if(!w.ContextMenu.IsOpen || !w.cfg.SeparateOpacity || !badge.IsVisible ||
               w.frame.Child.Opacity!=.8 || w.panelFill.Opacity!=.65)throw new InvalidDataException("Separate opacity");
            peer.Toggle();
            if(w.frame.Opacity!=.4 || w.frame.Child.Opacity!=1)throw new InvalidDataException("Global opacity");
            peer.Toggle();
            if(w.frame.Child.Opacity!=.8 || w.panelFill.Opacity!=.65)throw new InvalidDataException("Restored opacity");
            var openMenu=w.ContextMenu;
            async System.Threading.Tasks.Task InvokeSetting(string key){
                var item=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<System.Windows.Controls.MenuItem>(openMenu.Items),
                    item=>item.Header is string header && header==w.Tr(key));
                var invoke=(System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.MenuItemAutomationPeer(item);
                invoke.Invoke();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                if(!item.StaysOpenOnClick || w.ContextMenu!=openMenu || !openMenu.IsOpen)
                    throw new InvalidDataException("Menu closed after setting: "+key);
            }
            await InvokeSetting("항상 위");
            if(!w.Topmost || !System.Linq.Enumerable.Any(System.Linq.Enumerable.OfType<System.Windows.Controls.MenuItem>(openMenu.Items),
                item=>item.Header is string header && header==w.Tr("항상 위") && item.IsChecked))
                throw new InvalidDataException("Pin check state");
            await InvokeSetting("항상 위");
            await InvokeSetting("라이트 모드");
            if(!w.cfg.Light || w.menuSurface.Color!=((System.Windows.Media.SolidColorBrush)w.Surface).Color)
                throw new InvalidDataException("Live menu theme");
            await InvokeSetting("다크 모드");
            bool wasWide=w.cfg.Wide;
            await InvokeSetting(wasWide?"세로 배치":"가로 배치");
            if(w.cfg.Wide==wasWide)throw new InvalidDataException("Layout direction menu toggle");
            await InvokeSetting(wasWide?"가로 배치":"세로 배치");
            await InvokeSetting("헤드리스");
            if(w.cfg.Headless)throw new InvalidDataException("Header menu toggle");
            await InvokeSetting("헤드리스");
            if(w.frame.Child.Opacity!=.8 || w.panelFill.Opacity!=.65 || !badge.IsVisible)
                throw new InvalidDataException("Opacity controls changed during menu toggles");
            w.ContextMenu.IsOpen=false;
            var rule=w.SectionRule.Color;
            double coverage=rule.A/255d*w.frame.Child.Opacity;
            if(rule.R!=255 || System.Math.Abs(28+227*coverage-72)>1)
                throw new InvalidDataException("Rule contrast");
            for(int i=0;i<4;i++){
                await RightClick(w.groups.Children[i]);
                w.ContextMenu.IsOpen=false;
            }
            var legacy=System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Alpha":40,"BackgroundOnly":true}""",json)!;
            if(!legacy.SeparateOpacity || legacy.UiAlpha!=100)throw new InvalidDataException("Legacy opacity");
            w.cfg.Mode=LayoutMode.Stacked;
            w.cfg.Headless=false;
            w.LayoutPanel();
            w.CheckPanelEdges();
            w.dragging=true;
            var old=w.displayed[0];
            for(int i=0;i<10;i++){
                w.Left+=1;
                await System.Threading.Tasks.Task.Delay(20);
            }
            release.SetResult(true);
            for(int i=0;i<100 && w.busy;i++)await System.Threading.Tasks.Task.Delay(20);
            if(w.busy || calls!=4 || wrongThread!=0 || w.displayed[0]!=old)throw new InvalidDataException("Dispatch");
            w.dragging=false;
            w.ApplyChanges();
            for(int i=0;i<4;i++)
                if(w.displayed[i]?.Rows[0].Left!=42)throw new InvalidDataException("Deferred result");
            var first=w.groups.Children[0];
            w.Tick();
            if(first!=w.groups.Children[0] || !w.arrow.IsVisible || w.dots.IsVisible)throw new InvalidDataException("Idle state");
            if(w.Meter(cursor[0],61,5,w.Ink,1).Height!=2 ||
               w.Meter(cursor[1],61,5,w.Ink,1).Height!=5 ||
               w.Meter(cursor[2],61,5,w.Ink,1).Height!=5 ||
               w.Meter(new Limit("월간",72,0),61,5,w.Ink,1).Height!=2 ||
               w.Meter(new Limit("주간",72,0),50,5,w.Ink,1).Height!=2 ||
               w.Meter(new Limit("Gemini 주간",72,0),50,4,w.Ink,1).Height!=2 ||
               w.Meter(new Limit("5시간",72,0),50,5,w.Ink,1).Height!=5)
                throw new InvalidDataException("Limit bar thickness");
            async System.Threading.Tasks.Task Cycle(int count,bool manual=false){
                w.RefreshServices(manual);
                while(w.busy)await System.Threading.Tasks.Task.Delay(10);
                if(calls!=count)throw new InvalidDataException("Refresh schedule");
            }
            var same=new Snapshot(1,new[]{new Limit("a",10,20)});
            if(Moved(null,same) || Moved(same,same) || Moved(same,new(2,new[]{new Limit("a",10.04,20)})) ||
               !Moved(same,new(2,new[]{new Limit("a",9,20)})) || !Moved(same,new(2,new[]{new Limit("b",10,20)})) ||
               Pace(0,true,ClaudeCalm)!=ClaudeActive || Pace(0,false,ClaudeActive)!=ClaudeMid ||
               Pace(0,false,ClaudeMid)!=ClaudeCalm || Pace(0,false,ClaudeCalm)!=ClaudeCalm ||
               Pace(1,true,OtherCalm)!=OtherActive || Pace(1,false,OtherActive)!=OtherMid ||
               Pace(1,false,OtherMid)!=OtherCalm)
                throw new InvalidDataException("Usage change");
            if(w.gap[0]!=ClaudeActive || w.gap[1]!=OtherActive || w.due[0]-w.due[1]!=ClaudeActive-OtherActive)
                throw new InvalidDataException("Active intervals");
            w.due[1]=w.due[2]=w.due[3]=0;
            await Cycle(7);
            if(w.gap[1]!=OtherMid || w.gap[0]!=ClaudeActive)
                throw new InvalidDataException("Unchanged providers slow down");
            w.due[0]=w.due[1]=w.due[2]=w.due[3]=0;
            await Cycle(11);
            if(w.gap[0]!=ClaudeMid || w.gap[1]!=OtherCalm)throw new InvalidDataException("Unchanged Claude slows down");
            long held=w.due[0];
            await Cycle(14,true);
            if(w.due[0]!=held)throw new InvalidDataException("Manual refresh waits for Claude");
            w.retry[0]=Sources.Now+600;
            await Cycle(17,true);
            w.retry[0]=0;
            w.due[0]=0;
            await Cycle(21,true);
            if(w.gap[0]!=ClaudeCalm)throw new InvalidDataException("Claude stays on the slow interval");
            w.SetHidden(2,true);
            if(w.groups.Children[2].IsVisible)throw new InvalidDataException("Hide provider");
            w.due[0]=0;
            await Cycle(24,true);
            await w.TestService(2);
            if(calls!=25 || !w.Hidden(2) || w.states[2]!=ConnectionState.Connected)
                throw new InvalidDataException("Single service reconnect");
            w.retry[2]=Sources.Now+60;
            await w.TestService(2);
            if(calls!=25)throw new InvalidDataException("Rate-limited reconnect");
            w.cfg.Headless=true;
            w.LayoutPanel();
            for(int i=0;i<4;i++)w.SetHidden(i,true);
            var stack=(System.Windows.Controls.DockPanel)w.frame.Child;
            var head=(System.Windows.Controls.DockPanel)stack.Children[0];
            var restore=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<System.Windows.Controls.Button>(head.Children));
            if(!w.cfg.Headless || !restore.IsVisible || !w.IsVisible || w.groups.IsVisible || w.refresh.IsVisible ||
                !Equals(restore.Content,w.Tr("connections")))
                throw new InvalidDataException("All services hidden in headless mode");
            var openConnections=(System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(restore);
            openConnections.Invoke();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            var connectionMenu=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<System.Windows.Controls.MenuItem>(w.ContextMenu.Items),
                item=>item.Tag as string=="connections");
            if(!w.ContextMenu.IsOpen || !connectionMenu.IsSubmenuOpen)
                throw new InvalidDataException("Recovery header should open the connections submenu");
            w.ContextMenu.IsOpen=false;
            await Cycle(25,true);
            w.SetHidden(0,false);
            if(!w.cfg.Headless || restore.IsVisible || w.refresh.IsVisible || !w.groups.Children[0].IsVisible)
                throw new InvalidDataException("Restore headless mode when a service returns");
            w.SetHidden(0,true);
            w.cfg.Headless=false;
            w.LayoutPanel();
            if(!w.AllServicesHidden || w.groups.IsVisible || w.refresh.IsVisible ||
                !((System.Windows.Controls.DockPanel)w.frame.Child).Children[0].IsVisible)
                throw new InvalidDataException("All services hidden with header enabled");
            for(int i=0;i<4;i++)w.SetHidden(i,false);
            if(w.cfg.Headless || !w.refresh.IsVisible || !w.groups.IsVisible)
                throw new InvalidDataException("Restore regular header when a service returns");
            if(Sources.Diagnose(new System.ComponentModel.Win32Exception(2))!=ConnectionState.MissingCli ||
                Sources.Diagnose(new LoginRequired())!=ConnectionState.SignIn ||
                Sources.Diagnose(new MissingProfile())!=ConnectionState.MissingProfile ||
                Sources.Diagnose(new System.Net.Http.HttpRequestException())!=ConnectionState.Offline ||
                Sources.Diagnose(new Limited(12))!=ConnectionState.RateLimited ||
                Sources.Diagnose(new System.UnauthorizedAccessException())!=ConnectionState.AccessDenied ||
                Sources.Diagnose(new System.Threading.Tasks.TaskCanceledException())!=ConnectionState.Timeout)
                throw new InvalidDataException("Diagnosis");
            long wait=Sources.Now+900;
            w.cfg.RetryUntil[0]=wait;
            w.cfg.RetryUntil[1]=Sources.Now-30;
            w.RestoreHolds();
            var kept=System.Text.Json.JsonSerializer.Deserialize<Settings>(
                System.Text.Json.JsonSerializer.Serialize(new Settings{RetryUntil=(long[])w.cfg.RetryUntil.Clone(),Cache=new Snapshot?[4],X=1,Y=1},json),json)!;
            if(w.retry[0]!=wait || w.retry[1]!=0 || kept.RetryUntil==null || kept.RetryUntil.Length!=4 || kept.RetryUntil[0]!=wait)
                throw new InvalidDataException("Retry hold");
            w.cfg.RetryUntil[0]=0;
            w.retry[0]=0;
            w.CheckShell();
            w.Hide();
            w.Show();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            w.CheckShell();
            System.Console.WriteLine("UI, schedule and Windows shell checks OK");
            }catch(System.Exception ex){System.Console.Error.WriteLine(ex);System.Environment.ExitCode=1;}
            finally{w.Close();}
        };
        app.Run(w);
    }
}









 
partial class PanelWindow {
    void CheckShell(){
        int style=GetWindowLong(new System.Windows.Interop.WindowInteropHelper(this).Handle,GwlExStyle);
        if(ShowInTaskbar || (style & (WsExToolWindow|WsExAppWindow))!=WsExToolWindow)
            { System.Console.WriteLine($"Window switcher style failed {style:X8}");System.Environment.Exit(1); }
        if(Icon==null || tray.Icon==null || tray.Icon.Handle==System.IntPtr.Zero)
            { System.Console.WriteLine("Tray icon missing");System.Environment.Exit(1); }
    }
    void CheckPanelEdges(){
        var viewer=(System.Windows.Controls.ScrollViewer)groups.Parent;
        foreach(var target in new System.Windows.Controls.Control[]{viewer,refresh}){
            var focus=new System.Windows.Controls.Control{Style=target.FocusVisualStyle};
            var size=new System.Windows.Size(120,40);
            focus.Measure(size);
            focus.Arrange(new System.Windows.Rect(size));
            if(System.Windows.Media.VisualTreeHelper.GetChild(focus,0) is not System.Windows.Controls.Border ring ||
                ring.CornerRadius.TopLeft<14 || ring.IsHitTestVisible)
                throw new InvalidDataException("Focus outline");
        }
        var inner=frame.Child;
        if(inner.Clip is not System.Windows.Media.RectangleGeometry clip || clip.Rect.Size!=inner.RenderSize)
            throw new InvalidDataException("Panel clip size");
        foreach(double scale in new[]{1,1.25,1.5,2}){
            double pixel=1/scale;
            foreach(double x in new[]{pixel,inner.RenderSize.Width-pixel})
                foreach(double y in new[]{pixel,inner.RenderSize.Height-pixel})
                    if(clip.FillContains(new System.Windows.Point(x,y)))throw new InvalidDataException("Corner overflow");
        }
    }
}





using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CS2RegionPicker;
using Pop = CS2RegionPicker.MainWindow.PopItem;

static class Program
{
    static int checks;
    static void Check(bool success, string name)
    {
        if (!success) throw new Exception(name);
        checks++;
    }

    [STAThread]
    static void Main(string[] args)
    {
        var app = new Application();
        var dir = Directory.CreateTempSubdirectory("BlyatTests-");
        try
        {
            Logic(dir.FullName);
            Console.WriteLine($"{checks} logic checks passed");
            Render(args.FirstOrDefault() ?? dir.FullName);
            Console.WriteLine($"{checks} checks passed");
        }
        finally { dir.Delete(true); }
    }

    static void Logic(string folder)
    {
        var regions = new List<(string,List<string>)>{("fra",new(){"192.0.2.1"}),("ams",new(){"192.0.2.2"})};
        var expected = Firewall.Desired(regions, new());
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var atl = new Firewall.Rule("atl","192.0.2.1","",6,1);
        string label = Firewall.ReserveName(atl,used);
        Check(label=="BlyatBlocker - ATL - TCP IN" && Firewall.RegionCode(label)=="atl","app label");
        string second = Firewall.ReserveName(atl,used);
        Check(second==label+" #2" && Firewall.RegionCode(second)=="atl","unique labels");
        string old = "CS2RegionPicker_atl_tcp_in_bb571708799540849cdc660b17ac50eb";
        Check(Firewall.RegionCode(old)=="atl" && Firewall.RegionCode("BlyatBlocker other")==null,"legacy recognition");
        var prior = new Firewall.Snapshot(new(){new(old,"atl",atl)},true);
        var migrate = Firewall.Compare(prior,new[]{atl});
        Check(migrate.Add.Count==1 && migrate.Remove.Single().Name==old,"migration");
        prior.Entries.Add(new(label,"atl",atl));
        Check(Firewall.Compare(prior,new[]{atl}).Add.Count==0,"interrupted migration");
        Check(expected.Count == 8 && expected.All(r => r.Program == ""), "system scope");
        var entries = expected.Select((r,i) => new Firewall.Entry("test"+i,r.Code,r)).ToList();
        var actual = new Firewall.Snapshot(entries,true);
        var plan = Firewall.Compare(actual,expected);
        Check(plan.Add.Count + plan.Remove.Count == 0,"idempotence");
        plan = Firewall.Compare(actual,expected.Take(4));
        Check(plan.Add.Count == 0 && plan.Remove.Count == 4,"release one region");
        entries.RemoveAt(0);
        Check(Firewall.Compare(actual,expected).Add.Count == 1,"partial");
        entries.Add(new("extra","fra",null));
        entries.Add(new("duplicate",entries[0].Code,entries[0].Value));
        Check(Firewall.Compare(actual,expected).Remove.Count == 2,"invalid and duplicate");
        var paths = new[]{"cs2.exe","other.exe"}.Select(p=>Path.Combine(folder,p)).ToList();
        foreach(var p in paths) File.WriteAllText(p,"fixture");
        var scope = new ProgramScope { Mode=ScopeMode.Cs2, Cs2Path=paths[0], Programs=new(paths) };
        Check(Firewall.Desired(regions,scope).All(r=>r.Program.EndsWith("CS2.EXE")),"cs2");
        scope.Mode=ScopeMode.Custom;
        scope.Programs.Add(paths[0]);
        Check(Firewall.Desired(regions,scope).Count == 16,"multiple paths deduplicated");
        File.Delete(paths[0]);
        try { scope.Targets(); throw new Exception("missing executable"); } catch(InvalidDataException){ checks++; }
        Check(PingService.Summarize(new(){10,20,15},4)==new PingService.Sample(15,8,25),"statistics");
        Check(PingService.Summarize(new(),4)==new PingService.Sample(null,null,100),"timeout");
        var rows = Enumerable.Range(1,7).Select(i=>new Pop {Desc=i.ToString()}).ToList();
        for(int i=0;i<6;i++) rows[i].Record(new(i*10,1,0));
        rows[0].SetFlags(true,true);
        rows[5].SetFlags(true,false);
        MainWindow.SuggestRegions(rows,new(){Top=3});
        Check(rows.Select(p=>p.IsAllowed).SequenceEqual(new[]{false,true,true,true,false,true,true}),"ranking");
        MainWindow.SuggestRegions(rows,new(){Limit=10,BlockTimeouts=true,KeepFavorites=false});
        Check(rows.Single(p=>p.IsAllowed)==rows[1],"threshold");
        string file=Path.Combine(folder,"test.json");
        var profile=new RegionProfile {Name="Europe", Allowed=new(){"fra"}, Scope=scope};
        File.WriteAllText(file,JsonSerializer.Serialize(profile));
        Check(RegionProfile.Import(file).Allowed.Single()=="fra","import");
        File.WriteAllText(file,"{}");
        try { RegionProfile.Import(file); throw new Exception("bad profile"); } catch(InvalidDataException){ checks++; }
        AtomicFile.Write(file,JsonSerializer.Serialize(new AppSettings {Profiles=new(){profile},PendingAction="apply",Interval=9999}));
        Check(AppSettings.Load(file).Interval==600,"clamp");
        AtomicFile.Write(file,"{");
        var saved=AppSettings.Load(file);
        Check(saved.Profiles.Single().Scope.Mode==ScopeMode.Custom && saved.PendingAction=="apply","backup recovery");
    }

    static void Render(string dir)
    {
        Directory.CreateDirectory(dir);
        var s=App.Settings;
        s.Language="de"; s.DarkMode=false; s.Animations=false;
        var w=new MainWindow(true);
        var root=(FrameworkElement)w.Content;
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        void Call(string method,params object?[] values)=>typeof(MainWindow).GetMethod(method,flags)!.Invoke(w,values);
        var pops=(List<Pop>)typeof(MainWindow).GetField("_pops",flags)!.GetValue(w)!;
        int n=0;
        foreach(var (name,lat,lon) in new[]{("Frankfurt",50,9),("Amsterdam",52,5),("London",51,0),("Wien",48,16),("Madrid",40,-4),("Seattle",47,-122),("Mumbai",19,73),("Tokyo",36,140),("Sydney",-34,151),("New York",41,-74),("São Paulo",-23,-46),("Kapstadt",-34,18)})
        {
            var p=new Pop{Desc=name,Coord=(lat,lon),SubPops=new(){("r"+n,new(){"192.0.2.1"})},IsAllowed=n<5,Actual=n<7?MainWindow.RuleState.Allowed:MainWindow.RuleState.Blocked};
            Flags.SetCountry(p.PrimaryCode,new[]{"DE","NL","GB","AT","ES","US","IN","JP","AU","US","BR","ZA"}[n]);
            p.SetFlags(n==0,false);
            for(int j=0;j<15;j++) p.Record(new(12+n*12+j%4*3,3,0));
            pops.Add(p);n++;
        }
        var savedRules = Firewall.Desired(pops.Skip(7).SelectMany(p=>p.SubPops),new());
        var fixture = new Firewall.Snapshot(savedRules.Select((r,i)=>new Firewall.Entry("mock"+i,r.Code,r)).ToList(),true);
        w.ReadRules=()=>Task.FromResult(fixture);
        s.HasSelection=true;
        s.KnownCodes=pops.Select(p=>p.PrimaryCode).ToList();
        s.BlockedCodes=s.KnownCodes.Skip(7).ToList();
        s.AppliedFingerprint=(string)typeof(MainWindow).GetMethod("Fingerprint",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,new object[]{pops})!;
        Call("DisplayRules",fixture);
        w.RegionGrid.ItemsSource=pops;
        w.Map.SetPops(pops);
        Call("UpdatePickerUi");
        Call("ScheduleUiSync");
        void Paint(string name,int width,int height,double scale)
        {
            var size=new Size(width,height);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            w.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            root.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)(width*scale),(int)(height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            bmp.Render(root);
            Check(w.TablePane.Visibility==Visibility.Visible?w.RegionGrid.ActualHeight>90:w.Map.ActualHeight>90,name);
            if(name!="skip"){
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
                using var output=File.Create(Path.Combine(dir,name+".png"));encoder.Save(output);
            }
        }
        Paint("map",1080,810,1);
        Check(ReferenceEquals(s, App.Settings),"settings isolation");
        Check(w.ApplyBtn.Content.ToString()!.Contains("(2)"),"initial count");
        Check(w.Map.ActualWidth>800,"map width");
        Call("ToggleLog",w,new RoutedEventArgs());
        Check(w.LogPanel.Visibility==Visibility.Visible,"log expands");
        Call("ToggleLog",w,new RoutedEventArgs());
        s.DarkMode=null;Call("RefreshTheme");
        var expectedColor=ThemeManager.WindowsAppsUseDarkMode() ? "#FF181B20" : "#FFFFFFFF";
        Check(appColor()==expectedColor,"system theme");
        string appColor()=>Application.Current.Resources["WinBg"].ToString()!;
        foreach (var lang in Loc.Languages)
        {
            Loc.Set(lang.Code);Call("ApplyLanguage");
            foreach(bool dark in new[]{false,true})
            {
                s.DarkMode=dark;Call("RefreshTheme");
                foreach(double dpi in new[]{1.0,1.25,1.5,2.0})
                    Paint(dark && dpi==1?lang.Code:"skip",816,620,dpi);
            }
        }
        Loc.Set("de");Call("ApplyLanguage");
        Call("ToggleView",w,new RoutedEventArgs());
        Paint("table",960,710,1);
        w.SettingsOverlay.Visibility=Visibility.Visible;
        for(int i=0;i<7;i++){w.CategoryList.SelectedIndex=i;Paint("settings"+i,816,620,1);}
        w.SettingsOverlay.Visibility=Visibility.Collapsed;
        w.OpenPrograms();
        w.ModeBox.SelectedIndex=2;
        Call("IncludePrograms", (object)new[]{Environment.ProcessPath!});
        Paint("programs",816,620,1);
        Check(w.ProgramList.Items.Count==1,"program path");
        w.ProgramsOverlay.Visibility=Visibility.Collapsed;
        w.SearchBox.Text="London";
        Check(w.RegionGrid.Items.Count==1,"search");
        w.SearchBox.Clear();
        w.TableFilter.SelectedIndex=1;
        Check(w.RegionGrid.Items.Count==1,"favorites");
        w.TableFilter.SelectedIndex=0;
        w.AboutOverlay.Visibility=Visibility.Visible;
        Paint("about",816,620,1);
        w.AboutOverlay.Visibility=Visibility.Collapsed;
        new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        string view="";
        w.PresentDialog=dialog=>
        {
            var content=(FrameworkElement)dialog.Content;
            var bounds=new Size(dialog.Width,dialog.MaxHeight);
            content.Measure(bounds);
            content.Arrange(new Rect(new Size(bounds.Width,content.DesiredSize.Height)));
            content.UpdateLayout();
            Check(content.ActualHeight>90,view);
            ((System.Windows.Controls.ScrollViewer)content).Background=dialog.Background;
            var shot=new RenderTargetBitmap((int)bounds.Width,(int)content.ActualHeight,96,96,PixelFormats.Pbgra32);
            shot.Render(content);
            using var file=File.Create(Path.Combine(dir,view+".png"));
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(shot));png.Save(file);
            dialog.Close();
        };
        foreach(var action in new[]{"Profiles_Click","Continent_Click","Policy_Click","Diagnostics_Click","Review_Click"})
        {
            view=action;
            Call(action,w,new RoutedEventArgs());
        }
        Check(w.ApplyBtn.Content.ToString()!.Contains("(2)"),"pending count");
        Call("Discard_Click",w,new RoutedEventArgs());
        Check(!pops.Any(p=>p.IsPending),"discard");
    }
}

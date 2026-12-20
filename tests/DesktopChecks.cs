using CommandCenter;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Nodes;

static class DesktopChecks
{
    public static async Task Run()
    {
        const string secret = "0123456789abcdef0123456789abcdef";
        string name = "CommandCenter.Tests." + Guid.NewGuid().ToString("N");
        using var limit = new CancellationTokenSource(8000);
        var active = new JsonObject { ["Id"]="aurora",["Scene"]=1,["A"]=.75,["Hour"]=2,["Clock"]=true,["Audio"]=true };
        var options = new SceneOptions(0,38,735,false);
        var request = Aftertone.Preset(active,options);
        if (request["Id"]!.ToString()!="monsoon" || request["A"]!.GetValue<double>()!=.38 ||
            request["Hour"]!.GetValue<double>()!=12.25 || !request["Audio"]!.GetValue<bool>() ||
            active["Scene"]!.GetValue<int>()!=1) throw new Exception("Preset projection");
        foreach (var invalid in new[] {options with {Scene=16},options with {Rain=101},options with {Minutes=-1}})
        {
            try { Aftertone.Preset(active,invalid); throw new Exception("Scene bounds"); }
            catch (ActionFailure) {}
        }
        async Task Simulate()
        {
            JsonObject? trial = null;
            foreach (var operation in new[] {"state","try","cancel","state","state","try","confirm","state"})
            {
                using var server = new NamedPipeServerStream(name,PipeDirection.InOut,1,
                    PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(limit.Token);
                using var reader = new StreamReader(server);
                using var writer = new StreamWriter(server) { AutoFlush=true };
                var cmd = JsonNode.Parse((await reader.ReadLineAsync(limit.Token))!)!;
                if (cmd["Op"]!.ToString()!=operation) throw new Exception("Unexpected operation");
                if (operation == "try") trial = cmd["Preset"]!.AsObject();
                if (operation is "cancel" or "confirm")
                {
                    if (cmd["Token"]!.ToString()!=secret) throw new Exception("Wrong preview");
                    if (operation == "confirm") active=trial!;
                    trial=null;
                }
                await writer.WriteLineAsync(JsonSerializer.Serialize(new {
                    Ok=true, Token=trial==null ? null : secret, Library=new {Active=active,Enabled=true}
                }));
            }
        }
        var worker = Simulate();
        var engine = new Aftertone(name);
        foreach (string action in new[] {"wallPreview","wallRevert","wallPreview","wallKeep"})
        {
            var msg = JsonSerializer.Serialize(await engine.Execute(action,options,limit.Token));
            if (msg.Contains(secret) || action=="wallRevert" && active["Scene"]!.GetValue<int>()!=1 ||
                action=="wallKeep" && !msg.Contains("\"kept\":true")) throw new Exception("Preview state");
        }
        await worker;
        Console.WriteLine("PASS Aftertone isolated pipe, bounded settings, preview, revert, confirmation and private token");

        var complete = new TaskCompletionSource();
        var ui = new Thread(() => {
            try
            {
                using var form = new Form();
                var start = new Button { Text="Start sync" };
                var stop = new Button { Text="Stop",Enabled=false };
                form.Controls.AddRange([start,stop]);
                int clicks = 0;
                start.Click += (_,_) => { clicks++; start.Enabled=false; stop.Enabled=true; };
                stop.Click += (_,_) => { clicks++; start.Enabled=true; stop.Enabled=false; };
                _ = form.Handle; _ = start.Handle; _ = stop.Handle;
                foreach (bool value in new[]{true,true,false})
                    if (TufControls.Buttons(form.Handle,Environment.ProcessId,value,limit.Token)!=value)
                        throw new Exception("Button state");
                if (clicks!=2) throw new Exception("Duplicate button press");
                complete.SetResult();
            }
            catch(Exception e) { complete.SetException(e); }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        await complete.Task.WaitAsync(limit.Token);
        Console.WriteLine("PASS Start and Stop on isolated WinForms controls, including duplicate state");
    }
}

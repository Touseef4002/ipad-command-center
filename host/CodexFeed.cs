using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CommandCenter;

sealed class CodexFeed
{
    static readonly string[] Events = ["UserPromptSubmit","PostToolUse","PermissionRequest","Stop","Interrupt"];
    static readonly string[] States = ["Running","Running","Waiting for attention","Finished","Interrupted"];
    internal sealed record Entry(string Alias,string Status,long At);
    readonly List<Entry> sessions = [];
    public static string PipeName => "iPadCommandCenter.Codex."+Pairing.Digest(
        Aftertone.LocalPipe+AppContext.BaseDirectory.ToUpperInvariant());
    public volatile bool Unavailable;

    // Timestamp before reading the payload so a large event cannot overtake a newer one.
    internal static byte[]? Packet(Stream input,long started)
    {
        using var buffer = new MemoryStream();
        Span<byte> bytes = stackalloc byte[4096];
        int count;
        while ((count=input.Read(bytes))>0)
        {
            if (buffer.Length+count>1024*1024) return null;
            buffer.Write(bytes[..count]);
        }
        using var data = JsonDocument.Parse(buffer.GetBuffer().AsMemory(0,(int)buffer.Length));
        var root = data.RootElement;
        var id = root.GetProperty("session_id").GetString();
        int index = Array.IndexOf(Events,root.GetProperty("hook_event_name").GetString());
        if (id is not {Length:>=1 and <=256} || index<0) return null;
        return [(byte)index,..Convert.FromHexString(Pairing.Digest(id)[..8]),..BitConverter.GetBytes(started)];
    }

    public static void Forward(string name,Stream input)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            var started = new DateTimeOffset(process.StartTime).ToUnixTimeMilliseconds();
            using var pipe = new NamedPipeClientStream(".",name,PipeDirection.Out,PipeOptions.CurrentUserOnly);
            pipe.Connect(50);
            if (Packet(input,started) is { } data) pipe.Write(data);
        }
        catch (Exception) { } // An offline dashboard must never interfere with a Codex turn.
    }

    public async Task Listen(string name,CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                using var pipe = new NamedPipeServerStream(name,PipeDirection.In,1,PipeTransmissionMode.Byte,
                    PipeOptions.CurrentUserOnly|PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(ct);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(1000);
                byte[] packet = new byte[13];
                try { await pipe.ReadExactlyAsync(packet,limit.Token); }
                catch (Exception e) when (e is IOException or OperationCanceledException) { continue; }
                Record(packet,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception) { Unavailable=true; }
    }

    internal void Record(byte[] packet,long now)
    {
        long started = BitConverter.ToInt64(packet,5);
        if (packet[0]>=States.Length || started>now || started<now-30000) return;
        var alias = Convert.ToHexString(packet.AsSpan(1,4));
        lock (sessions)
        {
            if (sessions.Any(s=>s.Alias==alias && s.At>started)) return;
            sessions.RemoveAll(s=>s.Alias==alias);
            sessions.Insert(0,new(alias,States[packet[0]],started));
            if (sessions.Count>6) sessions.RemoveAt(6);
        }
    }

    public Entry[] Snapshot(long now)
    {
        lock (sessions)
        {
            sessions.RemoveAll(s=>now-s.At>=1800000);
            for (int i=0;i<sessions.Count;i++)
                if (now-sessions[i].At>=300000 && sessions[i].Status!="Unknown")
                    sessions[i]=sessions[i] with {Status="Unknown"};
            return sessions.ToArray();
        }
    }

    public static string HookPath => Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"hooks.json");

    public static void Configure(string path,bool install,Action persist)
    {
        var runtime = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(),"..","..","..","dotnet.exe"));
        var dll = typeof(CodexFeed).Assembly.Location;
        if (install && (!File.Exists(runtime) || !File.Exists(dll) || (runtime+dll).IndexOfAny(['%','!','"','$','\u0060'])>=0))
            throw new ActionFailure("Use the portable build from a simple local path.");
        var command = $"\"{runtime}\" \"{dll}\" --codex-event".Replace('\\','/');
        var prior = File.Exists(path) ? File.ReadAllBytes(path) : null;
        if (prior==null && !install) { persist(); return; }
        var file = prior==null ? new JsonObject() : JsonNode.Parse(prior)!.AsObject();
        var hooks = (file["hooks"] ??= new JsonObject()).AsObject();
        bool changed = install;
        foreach (var key in Events)
        {
            if (hooks[key]==null && !install) continue;
            var rules = (hooks[key] ??= new JsonArray()).AsArray();
            var wasEmpty = rules.Count==0;
            for (int i=rules.Count-1;i>=0;i--)
            {
                if (rules[i]?["hooks"] is JsonArray {Count:1} actions &&
                    actions[0]?["command"]?.GetValue<string>()==command)
                {
                    rules.RemoveAt(i);
                    changed = true;
                }
            }
            if (install) rules.Add(JsonSerializer.SerializeToNode(new {
                hooks=new[]{new { type="command",command,timeout=3,@async=true }}
            }));
            if (rules.Count==0 && !wasEmpty) hooks.Remove(key);
        }
        if (!changed) { persist(); return; }
        var updated = JsonSerializer.SerializeToUtf8Bytes(file,new JsonSerializerOptions {WriteIndented=true});
        if (prior!=null && prior.SequenceEqual(updated)) { persist(); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path+"."+Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp,updated);
            if (prior==null) File.Move(temp,path);
            else
            {
                if (!File.ReadAllBytes(path).SequenceEqual(prior)) throw new IOException();
                File.Replace(temp,path,path+".command-center.bak");
            }
            try { persist(); }
            catch
            {
                if (File.ReadAllBytes(path).SequenceEqual(updated))
                {
                    if (prior==null) File.Delete(path);
                    else File.Replace(path+".command-center.bak",path,null);
                }
                throw;
            }
        }
        finally { File.Delete(temp); }
    }
}

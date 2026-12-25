using CommandCenter;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

static class ActivityChecks
{
    sealed class Handler : HttpMessageHandler
    {
        public int Calls;
        public bool Stall;
        public required Func<HttpRequestMessage,HttpResponseMessage> Reply;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Calls++;
            if (req.Method!=HttpMethod.Get || req.RequestUri?.GetLeftPart(UriPartial.Authority)!="https://api.github.com")
                throw new Exception("Unexpected GitHub target");
            if (Stall) await Task.Delay(Timeout.Infinite,ct);
            return Reply(req);
        }
    }

    public static async Task Run(Action<bool,string> check)
    {
        var access = GitHubAccess.Create(["demo/app","Demo/App"],"test_token",null);
        check(access.Repositories.Length==1 && !JsonSerializer.Serialize(access).Contains("test_token"),"deduplicate repos and protect token");
        static HttpResponseMessage Ok(string data) => new(HttpStatusCode.OK) {
            Content=new StringContent(data), Headers={ETag=new("\"one\"")}
        };
        var handler = new Handler { Reply=req=>{
            if (req.Headers.Authorization?.Parameter!="test_token") throw new Exception("Missing fixture token");
            if (req.RequestUri!.AbsolutePath=="/user") return Ok("""{"login":"tester"}""");
            if (req.RequestUri.AbsolutePath=="/repos/demo/app/actions/runs")
                return Ok("""{"workflow_runs":[{"name":"Build","conclusion":"failure","head_branch":"dev"}]}""");
            if (!Uri.UnescapeDataString(req.RequestUri.Query).Contains("repo:demo/app is:open is:pr review-requested:tester"))
                throw new Exception("Bad review filter");
            return Ok("""{"total_count":1,"incomplete_results":false,"items":[{"number":7,"body":"private"}]}""");
        }};
        using var client = new HttpClient(handler);
        var feed = new GitHubFeed(access,client);
        async Task<GitHubFeed.Repository> Poll(long at) => (await feed.Poll(at,default)).Single();
        var first = await Poll(100);
        check(first.Build.Status=="failure" && first.Reviews?.Detail=="#7" && !JsonSerializer.Serialize(first).Contains("private"),
            "failed workflow and sanitized review requests");
        await Poll(159);
        check(handler.Calls==3,"visibility changes reuse the GitHub cooldown");
        handler.Reply=req=>req.Headers.IfNoneMatch.Single().Tag=="\"one\"" ?
            new(HttpStatusCode.NotModified) : throw new Exception("Missing ETag");
        var cached = await Poll(160);
        check(cached.Build.Checked==160 && cached.Build.Status=="failure" && cached.Reviews?.Count==1,"304 refresh retains results");
        handler.Reply=_=>new(HttpStatusCode.Unauthorized);
        check((await Poll(220)).Build is {Error:"Check token on PC",Checked:160},"expired token labels cached data");
        handler.Reply=_=>throw new HttpRequestException();
        check((await Poll(280)).Reviews?.Error=="GitHub unreachable","offline GitHub fallback");
        handler.Reply=_=>new(HttpStatusCode.TooManyRequests) { Headers={RetryAfter=new(TimeSpan.FromSeconds(360))} };
        await Poll(400);
        int calls = handler.Calls;
        check((await Poll(759)).Build.Error=="Rate limited" && handler.Calls==calls,"honor retry-after");
        handler.Reply=_=>new(HttpStatusCode.NotModified);
        check((await Poll(760)).Build is {Error:null,Checked:760},"GitHub recovers after cooldown");
        handler.Reply=req=>req.Headers.Authorization==null ? Ok("""{"workflow_runs":[]}""") : throw new Exception("Unexpected auth");
        var anon = new GitHubFeed(new(["demo/app"],null),client);
        check((await anon.Poll(100,default)).Single() is {Build.Status:"No runs",Reviews:null},"public repository without credentials");

        using var hide = new CancellationTokenSource();
        handler.Stall=true;
        var pending=anon.Poll(160,hide.Token);
        hide.Cancel();
        try { await pending; } catch (OperationCanceledException) { }
        calls=handler.Calls;
        handler.Stall=false;
        check(pending.IsCanceled && (await anon.Poll(161,default)).Single().Build.Error!=null && handler.Calls==calls,
            "hidden GitHub view cancels in-flight work and reopening respects cooldown");
        handler.Reply=_=>new(HttpStatusCode.Forbidden) { Headers={{"X-RateLimit-Remaining","0"},{"X-RateLimit-Reset","1200"}} };
        await anon.Poll(400,default);
        calls=handler.Calls;
        check((await anon.Poll(1199,default)).Single().Build.Error=="Rate limited" && calls==handler.Calls,
            "honor GitHub primary rate limit reset");

        var dir=Directory.CreateTempSubdirectory("activity checks ");
        var path=Path.Combine(dir.FullName,"hooks.json");
        try
        {
            const string other = """{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"unrelated"}]}]}}""";
            File.WriteAllText(path,other);
            try { CodexFeed.Configure(path,true,()=>throw new IOException()); } catch (IOException) { }
            check(File.ReadAllText(path)==other,"hook edits roll back when saving settings fails");
            CodexFeed.Configure(path,true,()=>{});
            CodexFeed.Configure(path,true,()=>{});
            var file = JsonNode.Parse(File.ReadAllText(path))!;
            check(file["hooks"]!["Stop"]!.AsArray().Count==2 && file["hooks"]!["Interrupt"]![0]!["hooks"]![0]!["async"]!.GetValue<bool>(),
                "Codex hook installation preserves existing commands and is idempotent");
            var command=file["hooks"]!["Interrupt"]![0]!["hooks"]![0]!["command"]!.GetValue<string>();
            var receiver=new CodexFeed();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var listening=receiver.Listen(CodexFeed.PipeName,limit.Token);
            using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo {
                FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe"),Arguments="/d /s /c \""+command+"\"",
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true
            })!;
            process.StandardInput.WriteLine("""{"session_id":"test","hook_event_name":"Interrupt"}""");
            process.StandardInput.Close();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
            check(process.ExitCode==0 && process.StandardOutput.ReadToEnd()=="{}","generated hook command exits without a Codex decision");
            while (receiver.Snapshot(0).Length==0) await Task.Delay(10,limit.Token);
            limit.Cancel();
            await listening;
            check(receiver.Snapshot(0).Single().Status=="Interrupted","end-to-end command delivers hook via isolated pipe");
            CodexFeed.Configure(path,false,()=>{});
            check(JsonNode.DeepEquals(JsonNode.Parse(other),JsonNode.Parse(File.ReadAllText(path))),"remove only Command Center hooks");
        }
        finally { dir.Delete(true); }

        var events=new CodexFeed();
        var name="command-center-tests-"+Guid.NewGuid();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var listen=events.Listen(name,stop.Token);
        try
        {
            foreach (var (kind,status) in new[] {("UserPromptSubmit","Running"),("PermissionRequest","Waiting for attention"),
                ("PostToolUse","Running"),("Stop","Finished"),("Interrupt","Interrupted")})
            {
                var input=JsonSerializer.SerializeToUtf8Bytes(new {session_id="sensitive",hook_event_name=kind,prompt="private",tool_input="private"});
                CodexFeed.Forward(name,new MemoryStream(input));
                while (events.Snapshot(0).SingleOrDefault()?.Status!=status) await Task.Delay(10,stop.Token);
            }
            var entry=events.Snapshot(0).Single();
            check(entry.Alias==Pairing.Digest("sensitive")[..8] && !JsonSerializer.Serialize(entry).Contains("private"),
                "same-user hook pipe transmits alias and status only");
            var late=CodexFeed.Packet(new MemoryStream(Encoding.UTF8.GetBytes(
                """{"session_id":"sensitive","hook_event_name":"PostToolUse"}""")),entry.At-1);
            events.Record(late!,entry.At);
            check(events.Snapshot(entry.At).Single().Status=="Interrupted","delayed Codex events do not reverse newer status");
            check(events.Snapshot(entry.At+300000).Single().Status=="Unknown" && events.Snapshot(entry.At+1800000).Length==0,
                "silent sessions turn unknown and expire");
        }
        finally { stop.Cancel(); await listen; }
    }
}

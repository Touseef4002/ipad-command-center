using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CommandCenter;

sealed record GitHubAccess(string[] Repositories, byte[]? Secret)
{
    public static GitHubAccess Create(IEnumerable<string> lines, string token, byte[]? previous)
    {
        var repos = lines.Select(s=>s.Trim()).Where(s=>s.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (repos.Length > 4 || repos.Any(r=>!Regex.IsMatch(r,@"\A[a-zA-Z0-9-]{1,39}/[a-zA-Z0-9_.-]{1,100}\z") ||
            r.EndsWith("/.") || r.EndsWith("/..")))
            throw new ActionFailure("Enter up to four repositories, one owner/repo per line.");
        if (token.Length > 512 || token.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='_'))
            throw new ActionFailure("Enter a GitHub token without spaces.");
        return new(repos, token.Length==0 ? previous :
            ProtectedData.Protect(Encoding.UTF8.GetBytes(token),null,DataProtectionScope.CurrentUser));
    }
}

sealed class GitHubFeed(GitHubAccess access, HttpClient http)
{
    public static readonly HttpClient Client = new(new HttpClientHandler {
        AllowAutoRedirect=false, UseCookies=false, AutomaticDecompression=DecompressionMethods.GZip
    }) { Timeout=TimeSpan.FromSeconds(7), MaxResponseContentBufferSize=1024*1024 };

    internal sealed record Signal(string? Status=null,string? Detail=null,long? Checked=null,string? Error=null,int? Count=null);
    internal sealed record Repository(string Name,Signal Build,Signal? Reviews);
    readonly Dictionary<string,(string? Tag,DateTimeOffset? Modified,Signal Value)> cache = [];
    readonly SemaphoreSlim gate = new(1);
    long next, limitedUntil;
    int failures;
    string? problem, login;
    Repository[]? latest;

    static Signal Read(JsonElement json,bool review)
    {
        if (review)
        {
            if (json.GetProperty("incomplete_results").GetBoolean()) throw new JsonException();
            var count = json.GetProperty("total_count").GetInt32();
            var ids = json.GetProperty("items").EnumerateArray().Take(5).Select(i=>"#"+i.GetProperty("number").GetInt32());
            return new(count==1 ? "1 review request" : $"{count} review requests",string.Join("  ",ids),Count:count);
        }
        var runs = json.GetProperty("workflow_runs");
        if (runs.GetArrayLength()==0) return new("No runs");
        var run = runs[0];
        var status = run.GetProperty("conclusion").GetString() ?? run.GetProperty("status").GetString() ?? "unknown";
        var detail = $"{run.GetProperty("name").GetString()} · {run.GetProperty("head_branch").GetString()}";
        return new(status.Replace('_',' '),detail.Length>100 ? detail[..100]+"…" : detail);
    }

    async Task<Signal> Fetch(string path,string? token,long now,CancellationToken ct)
    {
        cache.TryGetValue(path,out var old);
        Signal Stale(string error) => (old.Value ?? new Signal()) with {Error=error};
        if (problem != null) return Stale(problem);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,"https://api.github.com/"+path);
            request.Headers.UserAgent.ParseAdd("iPadCommandCenter/1.0");
            request.Headers.Add("X-GitHub-Api-Version","2026-03-10");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            if (token != null) request.Headers.Authorization = new("Bearer",token);
            if (old.Tag != null) request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(old.Tag));
            else request.Headers.IfModifiedSince = old.Modified;
            using var response = await http.SendAsync(request,ct);
            var headers = response.Headers;
            var retry = headers.RetryAfter;
            bool empty = headers.TryGetValues("X-RateLimit-Remaining",out var left) && left.FirstOrDefault()=="0";
            if (empty || retry != null || response.StatusCode==HttpStatusCode.TooManyRequests)
            {
                long resume = retry?.Date?.ToUnixTimeSeconds() ?? now+(long)Math.Ceiling(retry?.Delta?.TotalSeconds ?? 60);
                if (empty && headers.TryGetValues("X-RateLimit-Reset",out var reset) && long.TryParse(reset.FirstOrDefault(),out var stamp))
                    resume = Math.Max(resume,stamp+1);
                limitedUntil = Math.Max(limitedUntil,resume);
                problem = "Rate limited";
                if (!response.IsSuccessStatusCode && response.StatusCode!=HttpStatusCode.NotModified) return Stale(problem);
            }
            if (response.StatusCode==HttpStatusCode.Unauthorized) return Stale(problem="Check token on PC");
            if (response.StatusCode==HttpStatusCode.NotModified && old.Value != null)
            {
                old.Value = old.Value with {Checked=now};
                cache[path] = old;
                return old.Value;
            }
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity)
                return Stale("Check repository access");
            response.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            if (path=="user")
            {
                var name = body.RootElement.GetProperty("login").GetString();
                if (name==null || !Regex.IsMatch(name,@"\A[a-zA-Z0-9_-]{1,100}\z")) throw new JsonException();
                login = name;
                return new();
            }
            var value = Read(body.RootElement,path.StartsWith("search/")) with {Checked=now};
            cache[path] = (headers.ETag?.ToString(),response.Content.Headers.LastModified,value);
            return value;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        { return Stale(problem="GitHub unreachable"); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        { return Stale("Incomplete result"); }
    }

    // Share the cooldown across tab changes and reconnects, and never overlap requests.
    public async Task<Repository[]> Poll(long now,CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (latest != null && now<next) return latest;
            problem = now<limitedUntil ? "Rate limited" : null;
            if (now<next) problem ??= "Checking again soon";
            if (problem==null) next = now+60;
            string? token = null;
            if (access.Secret != null)
            {
                try { token=Encoding.UTF8.GetString(ProtectedData.Unprotect(access.Secret,null,DataProtectionScope.CurrentUser)); }
                catch (CryptographicException) { problem="Replace token on PC"; }
            }
            if (token!=null && login==null)
            {
                var identity = await Fetch("user",token,now,ct);
                problem ??= identity.Error;
            }
            List<Repository> rows = [];
            foreach (var repo in access.Repositories)
            {
                ct.ThrowIfCancellationRequested();
                var build = await Fetch($"repos/{repo}/actions/runs?per_page=1",token,now,ct);
                Signal? reviews = null;
                if (access.Secret!=null)
                {
                    var query = Uri.EscapeDataString($"repo:{repo} is:open is:pr review-requested:{login}");
                    reviews = await Fetch("search/issues?per_page=5&q="+query,token,now,ct);
                }
                rows.Add(new(repo,build,reviews));
            }
            failures = rows.Any(r=>r.Build.Error!=null || r.Reviews?.Error!=null) ? Math.Min(5,failures+1) : 0;
            int interval = Math.Max(token==null ? rows.Count : 1,1 << Math.Max(0,failures-1));
            next = Math.Max(limitedUntil,now+60*interval);
            return latest = rows.ToArray();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            latest = null;
            throw;
        }
        finally { gate.Release(); }
    }
}

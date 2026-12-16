using System.Threading.Channels;
using KpiWorkbook.SyncData;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KpiWorkbook.Sync.ErrorLog;

// The exception log: every Warning and above, from any part of the service, stored in sync.ErrorLog and shown on the
// read-only /errors page. Everything for it is in this folder and is turned on by builder.AddDbErrorLog() and
// app.MapErrorLog(), behind ErrorLog:Enabled. The rest of the service only uses ILogger, so retiring it means turning the
// flag off (or deleting this folder and those two lines) and dropping the table; logs can go to Serilog, Seq or
// Application Insights instead with no other change.

/// <summary>The structured fields a log entry may carry (from a logging scope), stored in their own columns.</summary>
public static class ErrorLogFields
{
    public const string Hospital = "HospitalSlug", Source = "Source", WeekStart = "WeekStart", JobId = "JobId";
}

/// <summary>How many entries could not be stored (the database was unreachable or the queue was full).</summary>
public sealed class ErrorLogStats
{
    private int _dropped;
    public int Dropped => _dropped;
    public void Drop(int n) => Interlocked.Add(ref _dropped, n);
}

public sealed class ErrorLogOptions
{
    public bool Enabled { get; set; } = true;
    public int RetentionDays { get; set; } = 30;
    public LogLevel MinLevel { get; set; } = LogLevel.Warning;
}

internal sealed record ErrorEntry(DateTime At, LogLevel Level, string Category, string Message, Exception? Exception,
    string? Hospital, string? Source, DateTime? WeekStart, long? JobId);

/// <summary>Hands Warning-and-above entries to a bounded queue; logging never waits on the database.</summary>
internal sealed class DbErrorLogProvider(Channel<ErrorEntry> queue, ErrorLogStats stats, LogLevel minLevel) : ILoggerProvider, ISupportExternalScope
{
    private readonly Channel<ErrorEntry> _queue = queue;
    private readonly ErrorLogStats _stats = stats;
    private readonly LogLevel _minLevel = minLevel;
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose() { }

    private sealed class Logger(DbErrorLogProvider p, string category) : ILogger
    {
        // EF Core and SqlClient report the same failures the service logs itself, and the writer's own failures would loop.
        private readonly bool _ignored = category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || category.StartsWith(typeof(ErrorLogWriter).FullName!, StringComparison.Ordinal);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => p._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => !_ignored && logLevel >= p._minLevel && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            string? hospital = null, source = null;
            DateTime? week = null;
            long? job = null;
            void Read(object? o)
            {
                if (o is not IEnumerable<KeyValuePair<string, object?>> kv) return;
                foreach (var (k, v) in kv)
                    switch (k)
                    {
                        case ErrorLogFields.Hospital: hospital = v?.ToString(); break;
                        case ErrorLogFields.Source: source = v?.ToString(); break;
                        case ErrorLogFields.WeekStart when v is DateTime d: week = d; break;
                        case ErrorLogFields.JobId when v is long l: job = l; break;
                    }
            }
            p._scopes.ForEachScope((scope, _) => Read(scope), (object?)null);
            Read(state);
            var entry = new ErrorEntry(DateTime.UtcNow, logLevel, category, formatter(state, exception), exception, hospital, source, week, job);
            if (!p._queue.Writer.TryWrite(entry)) p._stats.Drop(1);
        }
    }
}

/// <summary>Writes the queued entries to sync.ErrorLog in batches, cleaned of secrets; clears old rows daily.</summary>
internal sealed class ErrorLogWriter(Channel<ErrorEntry> queue, IDbContextFactory<SyncDbContext> dbs, HospitalDirectory directory,
    ErrorLogStats stats, ErrorLogOptions options) : BackgroundService
{
    private DateTime _lastCleanup = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<ErrorEntry>();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await queue.Reader.WaitToReadAsync(stoppingToken)) break;
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken); // let a burst gather into one batch
                while (batch.Count < 200 && queue.Reader.TryRead(out var e)) batch.Add(e);
                await WriteAsync(batch, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e)
            {
                stats.Drop(batch.Count);
                Console.Error.WriteLine($"Exception log: {batch.Count} entries not stored ({SyncSecrets.Mask(e.Message, directory.Secrets)})");
            }
            batch.Clear();
        }
    }

    private async Task WriteAsync(List<ErrorEntry> batch, CancellationToken ct)
    {
        if (batch.Count == 0) return;
        var secrets = directory.Secrets;
        var machine = Environment.MachineName;
        await using var db = await dbs.CreateDbContextAsync(ct);
        foreach (var e in batch)
        {
            var root = e.Exception;
            var message = Cut(SyncSecrets.Mask(e.Message, secrets), 4000)!;
            var type = root?.GetType().FullName;
            db.ErrorLog.Add(new SyncErrorLog
            {
                At = e.At, Level = e.Level.ToString(), Component = Cut(e.Category, 200)!, HospitalSlug = Cut(e.Hospital, 100), Source = Cut(e.Source, 20),
                WeekStart = e.WeekStart?.Date, JobId = e.JobId, ExceptionType = Cut(type, 300), Message = message,
                StackTrace = root is null ? null : SyncSecrets.Mask(root.StackTrace, secrets),
                Inner = root?.InnerException is null ? null : SyncSecrets.Mask(Flatten(root.InnerException), secrets),
                SqlErrorNumber = (root as SqlException ?? root?.InnerException as SqlException)?.Number,
                Fingerprint = SyncSecrets.Fingerprint(type, e.Category, root is null ? message : SyncSecrets.Mask(root.Message, secrets)),
                MachineName = machine,
            });
        }
        await db.SaveChangesAsync(ct);
        if (DateTime.UtcNow - _lastCleanup > TimeSpan.FromHours(12))
        {
            var before = DateTime.UtcNow.AddDays(-Math.Max(1, options.RetentionDays));
            await db.ErrorLog.Where(x => x.At < before).ExecuteDeleteAsync(ct);
            _lastCleanup = DateTime.UtcNow;
        }
    }

    private static string Flatten(Exception e)
    {
        var parts = new List<string>();
        for (var x = e; x is not null && parts.Count < 10; x = x.InnerException) parts.Add($"{x.GetType().FullName}: {x.Message}\n{x.StackTrace}");
        return string.Join("\n--- inner ---\n", parts);
    }

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

public static class ErrorLogSetup
{
    /// <summary>Turn the exception log on (unless ErrorLog:Enabled is false).</summary>
    public static WebApplicationBuilder AddDbErrorLog(this WebApplicationBuilder builder)
    {
        var o = builder.Configuration.GetSection("ErrorLog").Get<ErrorLogOptions>() ?? new ErrorLogOptions();
        if (!o.Enabled) return builder;
        var queue = Channel.CreateBounded<ErrorEntry>(new BoundedChannelOptions(5000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        var stats = new ErrorLogStats();
        builder.Services.AddSingleton(o);
        builder.Services.AddSingleton(queue);
        builder.Services.AddSingleton(stats);
        builder.Services.AddHostedService<ErrorLogWriter>();
        builder.Logging.AddProvider(new DbErrorLogProvider(queue, stats, o.MinLevel));
        return builder;
    }

    /// <summary>The /errors page and its read-only endpoints (none when the exception log is off).</summary>
    public static void MapErrorLog(this WebApplication app)
    {
        if (app.Services.GetService<ErrorLogOptions>() is null) return;
        app.MapGet("/errors", () =>
        {
            using var s = typeof(ErrorLogSetup).Assembly.GetManifestResourceStream("KpiWorkbook.Sync.ErrorLog.errors.html")!;
            using var r = new StreamReader(s);
            return Results.Content(r.ReadToEnd(), "text/html; charset=utf-8");
        });
        var api = app.MapGroup("/api/sync/errors");
        api.MapGet("", async (DateTime? from, DateTime? to, string? level, string? component, string? hospital, string? source, string? q, string? fingerprint,
            int? page, SyncDbContext db, CancellationToken ct) =>
        {
            var query = Filter(db, from, to, level, component, hospital, source, q);
            if (!string.IsNullOrWhiteSpace(fingerprint)) query = query.Where(e => e.Fingerprint == fingerprint);
            var total = await query.CountAsync(ct);
            var p = Math.Max(1, page ?? 1);
            var rows = await query.OrderByDescending(e => e.Id).Skip((p - 1) * 50).Take(50)
                .Select(e => new { e.Id, e.At, e.Level, e.Component, e.HospitalSlug, e.Source, e.WeekStart, e.JobId, e.ExceptionType, e.Message, e.Fingerprint })
                .ToListAsync(ct);
            return Results.Json(new { total, page = p, pageSize = 50, rows }, SyncReads.Json);
        });
        api.MapGet("/groups", async (DateTime? from, DateTime? to, string? level, string? component, string? hospital, string? source, string? q,
            SyncDbContext db, CancellationToken ct) =>
        {
            var start = from ?? DateTime.UtcNow.AddHours(-24);
            var rows = await Filter(db, from, to, level, component, hospital, source, q)
                .Select(e => new { e.Fingerprint, e.At, e.Level, e.ExceptionType, e.Component, e.Message, e.HospitalSlug }).ToListAsync(ct);
            var end = to ?? DateTime.UtcNow;
            var span = Math.Max(1, (end - start).TotalHours);
            var groups = rows.GroupBy(e => e.Fingerprint).Select(g =>
            {
                var last = g.MaxBy(e => e.At)!;
                var spark = new int[24];
                foreach (var e in g) spark[Math.Clamp((int)((e.At - start).TotalHours / span * 24), 0, 23)]++;
                return new
                {
                    fingerprint = g.Key, count = g.Count(), firstSeen = g.Min(e => e.At), lastSeen = last.At, level = last.Level, exceptionType = last.ExceptionType,
                    component = last.Component, message = last.Message, hospitals = g.Select(e => e.HospitalSlug).Where(h => h is not null).Distinct().ToList(), spark,
                };
            }).OrderByDescending(g => g.lastSeen).ToList();
            return Results.Json(new { from = start, to = end, groups }, SyncReads.Json);
        });
        api.MapGet("/{id:long}", async (long id, SyncDbContext db, CancellationToken ct) =>
            await db.ErrorLog.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct) is { } e ? Results.Json(e, SyncReads.Json) : Results.NotFound());
        api.MapGet("/count", async (SyncDbContext db, CancellationToken ct) =>
            Results.Json(new { last24h = await db.ErrorLog.CountAsync(e => e.At >= DateTime.UtcNow.AddHours(-24), ct) }, SyncReads.Json));
    }

    private static IQueryable<SyncErrorLog> Filter(SyncDbContext db, DateTime? from, DateTime? to, string? level, string? component, string? hospital, string? source, string? q)
    {
        var start = (from ?? DateTime.UtcNow.AddHours(-24)).ToUniversalTime();
        var query = db.ErrorLog.AsNoTracking().Where(e => e.At >= start);
        if (to is { } t) { var end = t.ToUniversalTime(); query = query.Where(e => e.At <= end); }
        if (!string.IsNullOrWhiteSpace(level)) query = query.Where(e => e.Level == level);
        if (!string.IsNullOrWhiteSpace(component)) query = query.Where(e => e.Component.Contains(component));
        if (!string.IsNullOrWhiteSpace(hospital)) query = query.Where(e => e.HospitalSlug == hospital);
        if (!string.IsNullOrWhiteSpace(source)) query = query.Where(e => e.Source == source);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(e => e.Message.Contains(q) || (e.ExceptionType != null && e.ExceptionType.Contains(q)));
        return query;
    }
}

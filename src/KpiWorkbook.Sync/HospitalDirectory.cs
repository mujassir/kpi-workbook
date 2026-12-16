using System.Text.RegularExpressions;
using KpiWorkbook.SyncData;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KpiWorkbook.Sync;

/// <summary>A hospital's HIS database, from STP_Project. The connection string stays in memory only.</summary>
public sealed record HisHospital(string ProjectId, string? SetupId, string? Name, string ConnectionString);

/// <summary>
/// Reads STP_Project from the HIS group database. Every project goes to sync.HisProject without its connection string
/// (the KPI app's list to pick hospitals from); the connection strings of the hospitals chosen there are kept in memory
/// only, and never logged, stored or returned.
/// </summary>
public sealed class HospitalDirectory(IOptions<SyncOptions> options, ILogger<HospitalDirectory> log)
{
    private readonly object _gate = new();
    private Dictionary<string, HisHospital> _chosen = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _secrets = new(StringComparer.OrdinalIgnoreCase);

    public DateTime? LastRefreshAt { get; private set; }
    public string? LastError { get; private set; }

    public HisHospital? Get(string projectId) { lock (_gate) return _chosen.GetValueOrDefault(projectId); }

    /// <summary>Server, database and user names of the group and hospital databases: hidden from every stored message.</summary>
    public IReadOnlyCollection<string> Secrets { get { lock (_gate) return _secrets.ToList(); } }

    private static readonly Regex Identifier = new(@"^\[?[A-Za-z_][A-Za-z0-9_ ]*\]?(\.\[?[A-Za-z_][A-Za-z0-9_ ]*\]?){0,2}$");

    private static string Quote(string name)
    {
        if (!Identifier.IsMatch(name)) throw new InvalidOperationException($"\"{name}\" is not a valid table or column name (GroupDb settings).");
        return string.Join('.', name.Split('.').Select(p => "[" + p.Trim('[', ']') + "]"));
    }

    /// <summary>Read STP_Project: refresh sync.HisProject and the chosen hospitals' connections.</summary>
    public async Task<int> RefreshAsync(SyncDbContext db, IReadOnlyCollection<string> chosenProjectIds, CancellationToken ct)
    {
        var o = options.Value.GroupDb;
        try
        {
            if (string.IsNullOrWhiteSpace(o.ConnectionString)) throw new InvalidOperationException("GroupDb:ConnectionString is not set.");
            var c = o.Columns;
            var sql = $"SELECT CONVERT(nvarchar(50), {Quote(c.ProjectId)}) AS ProjectId, "
                + (string.IsNullOrWhiteSpace(c.SetupId) ? "NULL" : $"CONVERT(nvarchar(50), {Quote(c.SetupId)})") + " AS SetupId, "
                + (string.IsNullOrWhiteSpace(c.Name) ? "NULL" : $"CONVERT(nvarchar(200), {Quote(c.Name)})") + " AS Name, "
                + $"CONVERT(nvarchar(max), {Quote(c.ConnectionString)}) AS ConnectionString FROM {Quote(o.ProjectTable)}";
            var rows = new List<HisHospital>();
            await using (var conn = new SqlConnection(o.ConnectionString))
            {
                await conn.OpenAsync(ct);
                await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 60 };
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    if (r.IsDBNull(0)) continue;
                    rows.Add(new HisHospital(r.GetString(0).Trim(), r.IsDBNull(1) ? null : r.GetString(1).Trim(), r.IsDBNull(2) ? null : r.GetString(2).Trim(),
                        r.IsDBNull(3) ? "" : r.GetString(3)));
                }
            }

            var now = DateTime.UtcNow;
            var known = await db.HisProjects.ToDictionaryAsync(p => p.ProjectId, StringComparer.OrdinalIgnoreCase, ct);
            foreach (var row in rows.DistinctBy(x => x.ProjectId, StringComparer.OrdinalIgnoreCase))
            {
                if (!known.TryGetValue(row.ProjectId, out var p)) db.HisProjects.Add(p = new SyncHisProject { ProjectId = row.ProjectId });
                p.SetupId = row.SetupId; p.Name = row.Name; p.SeenAt = now;
            }
            await db.SaveChangesAsync(ct);

            var chosen = new Dictionary<string, HisHospital>(StringComparer.OrdinalIgnoreCase);
            var secrets = new HashSet<string>(SyncSecrets.Parts(o.ConnectionString), StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows.Where(x => chosenProjectIds.Contains(x.ProjectId, StringComparer.OrdinalIgnoreCase)))
            {
                var cs = string.IsNullOrWhiteSpace(o.HospitalConnectionAppend) ? row.ConnectionString
                    : row.ConnectionString.TrimEnd().TrimEnd(';') + ";" + o.HospitalConnectionAppend;
                chosen[row.ProjectId] = row with { ConnectionString = cs };
                foreach (var s in SyncSecrets.Parts(cs)) secrets.Add(s);
            }
            lock (_gate) { _chosen = chosen; _secrets = secrets; }
            LastRefreshAt = now;
            LastError = null;
            return rows.Count;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LastError = SyncSecrets.Mask(e.Message, Secrets);
            log.LogError(e, "Could not read {Table} from the HIS group database", o.ProjectTable);
            throw;
        }
    }
}

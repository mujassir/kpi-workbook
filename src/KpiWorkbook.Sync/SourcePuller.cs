using System.Data;
using KpiWorkbook.SyncData;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace KpiWorkbook.Sync;

/// <summary>
/// Runs a report procedure on a hospital database for one week and reads every result set, values typed as the
/// Excel reader gives them (see <see cref="SyncResultSets"/>).
/// </summary>
public sealed class SourcePuller(IOptions<SyncOptions> options)
{
    public SourceOptions? Source(string kind) => options.Value.Sources.GetValueOrDefault(kind) is { Procedure.Length: > 0 } s ? s : null;

    /// <summary>The value of a configured parameter for this week and hospital.</summary>
    public static object ParameterValue(string token, DateTime weekStart, HisHospital h) => token.Trim() switch
    {
        "{From}" => weekStart.Date,
        "{To}" => weekStart.Date.AddDays(6),
        "{ToExclusive}" => weekStart.Date.AddDays(7),
        "{ProjectId}" => h.ProjectId,
        "{SetupId}" => (object?)h.SetupId ?? DBNull.Value,
        var literal => literal,
    };

    public async Task<List<SyncResultSet>> PullAsync(HisHospital h, string kind, DateTime weekStart, int timeoutSec, CancellationToken ct)
    {
        var src = Source(kind) ?? throw new InvalidOperationException($"No procedure is set for {SyncSources.Label(kind)} (Sources:{kind}:Procedure).");
        await using var conn = new SqlConnection(h.ConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = new SqlCommand(src.Procedure, conn) { CommandType = CommandType.StoredProcedure, CommandTimeout = timeoutSec };
        foreach (var (name, token) in src.Parameters)
        {
            var value = ParameterValue(token, weekStart, h);
            var p = cmd.Parameters.AddWithValue(name.StartsWith('@') ? name : "@" + name, value);
            if (value is DateTime) p.SqlDbType = SqlDbType.DateTime2;
        }
        var sets = new List<SyncResultSet>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        do
        {
            if (r.FieldCount == 0) continue;
            var columns = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToArray();
            var rows = new List<object?[]>();
            while (await r.ReadAsync(ct))
            {
                var row = new object?[r.FieldCount];
                for (var i = 0; i < row.Length; i++) row[i] = SyncResultSets.Normalize(r.GetValue(i));
                rows.Add(row);
            }
            sets.Add(new SyncResultSet(columns, rows));
        } while (await r.NextResultAsync(ct));
        return sets;
    }

    public sealed record ProcParam(string Name, string Type, bool Output);
    public sealed record ProcColumn(string Name, string? Type);
    public sealed record ProcInfo(string Name, DateTime Modified, List<ProcParam> Parameters, List<ProcColumn>? Columns, string? ColumnsError);
    public sealed record Discovery(string Hospital, List<ProcInfo> Procedures, Dictionary<string, string?> Configured);

    /// <summary>
    /// The hospital database's stored procedures whose names match the filter, with their parameters and first result set
    /// (sys.procedures, sys.parameters, sys.dm_exec_describe_first_result_set): to find and check each report's procedure.
    /// Reads metadata only.
    /// </summary>
    public async Task<Discovery> DiscoverAsync(string hospital, HisHospital h, string? filter, CancellationToken ct)
    {
        await using var conn = new SqlConnection(h.ConnectionString);
        await conn.OpenAsync(ct);
        var procs = new List<(int Id, string Name, DateTime Modified)>();
        await using (var cmd = new SqlCommand("""
            SELECT TOP 200 p.object_id, SCHEMA_NAME(p.schema_id) + '.' + p.name, p.modify_date FROM sys.procedures p
            WHERE p.is_ms_shipped = 0 AND (@f IS NULL OR p.name LIKE '%' + @f + '%') ORDER BY p.name
            """, conn))
        {
            cmd.Parameters.AddWithValue("@f", string.IsNullOrWhiteSpace(filter) ? DBNull.Value : filter.Trim());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) procs.Add((r.GetInt32(0), r.GetString(1), r.GetDateTime(2)));
        }
        var configured = options.Value.Sources.ToDictionary(s => s.Key, s => (string?)s.Value.Procedure, StringComparer.OrdinalIgnoreCase);
        var list = new List<ProcInfo>();
        foreach (var (id, name, modified) in procs)
        {
            var ps = new List<ProcParam>();
            await using (var cmd = new SqlCommand("SELECT name, TYPE_NAME(user_type_id), is_output FROM sys.parameters WHERE object_id = @id ORDER BY parameter_id", conn))
            {
                cmd.Parameters.AddWithValue("@id", id);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) ps.Add(new ProcParam(r.GetString(0), r.GetString(1), r.GetBoolean(2)));
            }
            List<ProcColumn>? cols = null;
            string? colsError = null;
            // Only for the configured procedures and a short list: describing a result set compiles the procedure.
            if (procs.Count <= 25 || configured.Values.Any(v => string.Equals(v, name, StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    cols = [];
                    await using var cmd = new SqlCommand("SELECT name, system_type_name, error_message FROM sys.dm_exec_describe_first_result_set_for_object(@id, 0) ORDER BY column_ordinal", conn);
                    cmd.Parameters.AddWithValue("@id", id);
                    await using var r = await cmd.ExecuteReaderAsync(ct);
                    while (await r.ReadAsync(ct))
                    {
                        if (!r.IsDBNull(2)) { colsError = r.GetString(2); continue; }
                        cols.Add(new ProcColumn(r.IsDBNull(0) ? "(no name)" : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)));
                    }
                }
                catch (SqlException e) { colsError = e.Message; }
            }
            list.Add(new ProcInfo(name, modified, ps, cols, colsError));
        }
        return new Discovery(hospital, list, configured);
    }
}

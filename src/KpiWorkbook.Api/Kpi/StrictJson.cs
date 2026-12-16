using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KpiWorkbook.Api.Kpi;

/// <summary>
/// Reads an imported JSON file strictly, so a file that is not exactly what the app exports changes nothing:
/// an unknown (or misspelled) field, a value of the wrong JSON type (a number written as a string included), and a missing
/// or null value where the file type has a non-nullable one are each an error that names the field's path, e.g. kpis[3].definition.unit.
/// </summary>
public static class StrictJson
{
    private static readonly JsonSerializerOptions Options = new(KpiService.Json)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    /// <summary>The file as T, or an AppError.Invalid that starts with what (e.g. "This is not a KPI Engine setup file").</summary>
    public static T Read<T>(JsonElement body, string what) where T : class
    {
        if (body.ValueKind != JsonValueKind.Object) throw AppError.Invalid($"{what}: the file is not a JSON object.");
        T? file;
        try { file = body.Deserialize<T>(Options); }
        catch (JsonException e) { throw AppError.Invalid($"{what}: {Explain(e)}"); }
        catch (InvalidOperationException e) { throw AppError.Invalid($"{what}: {e.Message}"); }
        if (file is null) throw AppError.Invalid($"{what}: the file is empty.");
        var missing = new List<string>();
        CheckNulls(file, "", missing, new NullabilityInfoContext());
        if (missing.Count > 0)
            throw AppError.Invalid($"{what}: {(missing.Count == 1 ? "a field is" : $"{missing.Count} fields are")} missing or null: "
                + string.Join(", ", missing.Take(10)) + (missing.Count > 10 ? $" and {missing.Count - 10} more" : "") + ".");
        return file;
    }

    /// <summary>The serializer's message, made readable: where in the file and what was wrong.</summary>
    private static string Explain(JsonException e)
    {
        var path = string.IsNullOrEmpty(e.Path) || e.Path == "$" ? "the file" : e.Path.TrimStart('$', '.');
        var m = e.Message;
        if (m.Contains("could not be mapped to any .NET member", StringComparison.Ordinal))
        {
            // "The JSON property 'x' could not be mapped to any .NET member contained in type '...'."
            var name = m.Split('\'') is { Length: > 2 } parts ? parts[1] : "?";
            return $"{path} has a field '{name}' that this file type does not have.";
        }
        if (m.Contains("could not be converted to", StringComparison.Ordinal))
            return $"{path} has a value of the wrong type ({TypeOf(m)}).";
        return $"{path}: {m.Split(" Path:")[0]}";
    }

    private static string TypeOf(string message)
    {
        var t = message.Split(" to ").LastOrDefault()?.Split('.').FirstOrDefault()?.Trim() ?? "";
        return t switch
        {
            "System" when message.Contains("String") => "text expected",
            "System" when message.Contains("Int32") || message.Contains("Double") || message.Contains("Decimal") => "a number expected",
            "System" when message.Contains("Boolean") => "true or false expected",
            "System" when message.Contains("DateTime") => "a date and time expected",
            "System" when message.Contains("List") => "a list expected",
            _ => message.Contains("String") ? "text expected" : message.Contains("Boolean") ? "true or false expected"
                : message.Contains("Int32") || message.Contains("Double") ? "a number expected" : message.Contains("List") ? "a list expected" : "not what the file type holds",
        };
    }

    /// <summary>Every non-nullable reference value of the records that is null, by its JSON path (camelCase, as the file writes it).</summary>
    private static void CheckNulls(object value, string path, List<string> missing, NullabilityInfoContext nullability)
    {
        var type = value.GetType();
        if (type.IsPrimitive || value is string or decimal or DateTime or JsonElement || type.IsEnum) return;
        if (value is IDictionary dict)
        {
            foreach (DictionaryEntry e in dict)
                if (e.Value is null) { if (!IsJsonElement(type)) missing.Add($"{path}.{e.Key}"); }
                else CheckNulls(e.Value, $"{path}.{e.Key}", missing, nullability);
            return;
        }
        if (value is IList list)
        {
            for (var i = 0; i < list.Count; i++)
                if (list[i] is { } item) CheckNulls(item, $"{path}[{i}]", missing, nullability);
                else missing.Add($"{path}[{i}]");
            return;
        }
        if (type.Namespace?.StartsWith("KpiWorkbook", StringComparison.Ordinal) != true) return;
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || p.PropertyType.IsValueType) continue;
            var name = JsonNamingPolicy.CamelCase.ConvertName(p.Name);
            var at = path.Length == 0 ? name : $"{path}.{name}";
            var v = p.GetValue(value);
            if (v is null)
            {
                if (nullability.Create(p).ReadState == NullabilityState.NotNull) missing.Add(at);
                continue;
            }
            CheckNulls(v, at, missing, nullability);
        }
    }

    private static bool IsJsonElement(Type dictType) =>
        dictType.IsGenericType && dictType.GetGenericArguments().LastOrDefault() == typeof(JsonElement);
}

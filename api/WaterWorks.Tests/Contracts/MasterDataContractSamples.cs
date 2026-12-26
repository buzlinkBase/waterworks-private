using System.Collections;
using System.Reflection;
using System.Text.Json;
using Onepunch.MasterData.Contracts;
using Xunit;

namespace Onepunch.MasterData.ContractTests;

/// <summary>
/// The same test and the same master-data-contract-samples.json are in Tenant Service, hrms-api, Procurement, Accounting and Water Works. Each repository
/// reads every message into its own copy of the records and writes it back: a field renamed, moved or removed in one copy
/// comes back different. To add a field, add it to every copy and write the sample again
/// (set WRITE_MASTER_DATA_SAMPLES to the file's path and run this test in Tenant Service).
/// </summary>
public class MasterDataContractSamples
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static string SamplePath => Path.Combine(AppContext.BaseDirectory, "Contracts", "master-data-contract-samples.json");

    private static IReadOnlyList<Type> Records => typeof(MasterRecordChanged).Assembly.GetTypes()
        .Where(t => t.Namespace == typeof(MasterRecordChanged).Namespace && t is { IsClass: true, IsAbstract: false } && t.GetConstructor(Type.EmptyTypes) is not null && !t.Name.Contains('<')).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();

    [Fact]
    public void EveryMessage_ReadsTheSameAsInTheOtherSystems()
    {
        if (Environment.GetEnvironmentVariable("WRITE_MASTER_DATA_SAMPLES") is { Length: > 0 } path)
            File.WriteAllText(path, JsonSerializer.Serialize(new { types = EventTypes(), records = Records.ToDictionary(t => t.Name, Filled) }, Json).ReplaceLineEndings("\n") + "\n");

        using var sample = JsonDocument.Parse(File.ReadAllText(SamplePath));
        Assert.Equal(sample.RootElement.GetProperty("types").Deserialize<Dictionary<string, string>>(), EventTypes());
        var records = sample.RootElement.GetProperty("records").EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
        Assert.Equal(records.Keys.Order(StringComparer.Ordinal), Records.Select(t => t.Name));
        foreach (var type in Records)
        {
            var read = JsonSerializer.Deserialize(records[type.Name].GetRawText(), type, Json);
            Assert.True(JsonElement.DeepEquals(records[type.Name], JsonSerializer.SerializeToElement(read, type, Json)), $"{type.Name} is not the same as in the other systems.");
        }
    }

    private static Dictionary<string, string> EventTypes() => typeof(MasterRecordSources).GetFields(BindingFlags.Public | BindingFlags.Static).OrderBy(f => f.Name, StringComparer.Ordinal).ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);

    private static object Filled(Type type)
    {
        var item = Activator.CreateInstance(type)!;
        foreach (var p in type.GetProperties().Where(p => p.CanWrite)) p.SetValue(item, Value(p.PropertyType, p.Name));
        return item;
    }

    private static object Value(Type type, string name)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        if (t == typeof(string)) return name + "-1";
        if (t == typeof(int)) return 7;
        if (t == typeof(decimal)) return 1234.56m;
        if (t == typeof(bool)) return true;
        if (t == typeof(Guid)) return Guid.Parse("11111111-2222-3333-4444-555555555555");
        if (t == typeof(DateOnly)) return new DateOnly(2026, 1, 31);
        if (t == typeof(DateTime)) return new DateTime(2026, 1, 31, 8, 30, 0, DateTimeKind.Utc);
        if (t.IsGenericType && typeof(IList).IsAssignableFrom(t)) { var list = (IList)Activator.CreateInstance(t)!; list.Add(Value(t.GenericTypeArguments[0], name)); return list; }
        return Filled(t);
    }
}

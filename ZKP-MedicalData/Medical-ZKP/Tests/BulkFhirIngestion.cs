using System.Text.Json;

namespace Medical_ZKP.Tests;

public sealed record BulkPatientRecord(string PatientId, Dictionary<string, int> Metrics);

public static class BulkFhirIngestion
{
    private static readonly string DataRoot = LocateBulkDataset();

    private static readonly Dictionary<string, (string Key, double Scale)> LoincToKey = new()
    {

        { "2345-7",  ("glucose_fasting",    1)  },
        { "4548-4",  ("hba1c_x10",         10) },
        { "2093-3",  ("cholesterol_total",  1) },
        { "13457-7", ("cholesterol_ldl",    1) },
        { "2089-1",  ("cholesterol_ldl",    1) },
        { "18262-6", ("cholesterol_ldl",    1) },
        { "2085-9",  ("cholesterol_hdl",    1) },
        { "2571-8",  ("triglycerides",      1) },
        { "718-7",   ("hemoglobin_x10",    10) },
        { "6690-2",  ("wbc_count_x10",     10) },
        { "789-8",   ("rbc_count_x10",     10) },
        { "777-3",   ("platelet_count",     1) },
        { "2160-0",  ("creatinine_x10",    10) },
        { "33914-3", ("egfr",               1) },
        { "62238-1", ("egfr",               1) },

        { "8867-4",  ("heart_rate",         1) },
        { "8310-5",  ("body_temperature_x10", 10) },
        { "9279-1",  ("respiratory_rate",   1) },
        { "2708-6",  ("oxygen_saturation",  1) },
        { "39156-5", ("bmi_x10",           10) },

        { "8480-6",  ("blood_pressure_systolic",  1) },
        { "8462-4",  ("blood_pressure_diastolic", 1) },
    };

    private const string BloodPressurePanelLoinc = "85354-9";

    public static IReadOnlyList<BulkPatientRecord> LoadPatients(int maxPatients = int.MaxValue)
    {
        var byPatient = new Dictionary<string, Dictionary<string, (int Value, DateTime EffectiveAt)>>();
        var jsonOptions = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        var observationShards = Directory.GetFiles(DataRoot, "Observation.*.ndjson")
            .OrderBy(p => p)
            .ToArray();

        if (observationShards.Length == 0)
            throw new InvalidOperationException($"No Observation.*.ndjson files found in {DataRoot}");

        foreach (var shard in observationShards)
        {
            using var reader = new StreamReader(shard);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;

                JsonDocument doc;
                try { doc = JsonDocument.Parse(line, jsonOptions); }
                catch (JsonException) { continue; }

                using (doc)
                {
                    var root = doc.RootElement;

                    if (!root.TryGetProperty("subject", out var subj) ||
                        !subj.TryGetProperty("reference", out var refProp))
                        continue;
                    var subjectRef = refProp.GetString();
                    if (subjectRef is null || !subjectRef.StartsWith("Patient/", StringComparison.Ordinal))
                        continue;
                    var patientId = subjectRef.AsSpan("Patient/".Length).ToString();

                    var effectiveAt = TryReadDateTime(root, "effectiveDateTime")
                                      ?? TryReadDateTime(root, "issued")
                                      ?? DateTime.MinValue;

                    var loinc = ExtractLoinc(root);
                    if (loinc is null) continue;

                    if (loinc == BloodPressurePanelLoinc)
                    {
                        if (!root.TryGetProperty("component", out var components) ||
                            components.ValueKind != JsonValueKind.Array)
                            continue;

                        foreach (var component in components.EnumerateArray())
                        {
                            var compLoinc = ExtractLoinc(component);
                            if (compLoinc is null) continue;
                            if (!LoincToKey.TryGetValue(compLoinc, out var compMapping)) continue;
                            if (!component.TryGetProperty("valueQuantity", out var compQty) ||
                                !compQty.TryGetProperty("value", out var compVal) ||
                                compVal.ValueKind != JsonValueKind.Number) continue;
                            var scaled = (int)Math.Round(compVal.GetDouble() * compMapping.Scale);
                            if (scaled <= 0) continue;
                            StoreLatest(byPatient, patientId, compMapping.Key, scaled, effectiveAt);
                        }
                        continue;
                    }

                    if (!LoincToKey.TryGetValue(loinc, out var mapping)) continue;
                    if (!root.TryGetProperty("valueQuantity", out var qty) ||
                        !qty.TryGetProperty("value", out var v) ||
                        v.ValueKind != JsonValueKind.Number) continue;

                    var scaledValue = (int)Math.Round(v.GetDouble() * mapping.Scale);
                    if (scaledValue <= 0) continue;
                    StoreLatest(byPatient, patientId, mapping.Key, scaledValue, effectiveAt);
                }
            }
        }

        return byPatient
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(maxPatients)
            .Select(kv => new BulkPatientRecord(
                kv.Key,
                kv.Value.ToDictionary(p => p.Key, p => p.Value.Value)))
            .ToList();
    }

    private static void StoreLatest(
        Dictionary<string, Dictionary<string, (int Value, DateTime EffectiveAt)>> byPatient,
        string patientId, string key, int value, DateTime effectiveAt)
    {
        if (!byPatient.TryGetValue(patientId, out var perMetric))
        {
            perMetric = new Dictionary<string, (int, DateTime)>(StringComparer.Ordinal);
            byPatient[patientId] = perMetric;
        }
        if (!perMetric.TryGetValue(key, out var existing) || effectiveAt >= existing.EffectiveAt)
        {
            perMetric[key] = (value, effectiveAt);
        }
    }

    private static string? ExtractLoinc(JsonElement element)
    {
        if (!element.TryGetProperty("code", out var code)) return null;
        if (!code.TryGetProperty("coding", out var coding) || coding.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var c in coding.EnumerateArray())
        {
            if (c.TryGetProperty("system", out var sysProp) &&
                sysProp.ValueKind == JsonValueKind.String &&
                sysProp.GetString() == "http://loinc.org" &&
                c.TryGetProperty("code", out var codeProp) &&
                codeProp.ValueKind == JsonValueKind.String)
            {
                return codeProp.GetString();
            }
        }
        return null;
    }

    private static DateTime? TryReadDateTime(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var p)) return null;
        if (p.ValueKind != JsonValueKind.String) return null;
        return DateTime.TryParse(p.GetString(), out var dt) ? dt : null;
    }

    private static string LocateBulkDataset()
    {

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "FHIR_DATA", "sample-bulk-fhir-datasets-1000-patients");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException(
            "Could not locate FHIR_DATA/sample-bulk-fhir-datasets-1000-patients/ by walking up from the test binary.");
    }
}

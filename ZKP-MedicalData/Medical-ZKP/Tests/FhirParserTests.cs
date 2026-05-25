using Medical_ZKP.Services;
using Xunit;
using Xunit.Abstractions;

namespace Tests;

public class FhirParserTests
{
    private readonly ITestOutputHelper _output;
    private readonly FhirParserService _parser = new();

    private readonly string _testBundlePath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory,
        "..", "..", "..",
      "test_data", "patient_fhir_bundle.json");

    public FhirParserTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void ExtractBloodWorkResults_ShouldReturnAllExpectedKeys()
    {
        var json = File.ReadAllText(_testBundlePath);
        var results = _parser.ExtractBloodWorkResults(json);

        _output.WriteLine($"Found {results.Count} blood work items:");
        foreach (var kvp in results)
            _output.WriteLine($"  {kvp.Key} => {kvp.Value}");

        Assert.True(results.Count > 0, "Should extract at least some blood work data");

        Assert.Equal("95", results["glucose_fasting"]);
        Assert.Equal("5.4", results["hba1c"]);
        Assert.Equal("185", results["cholesterol_total"]);
        Assert.Equal("110", results["cholesterol_ldl"]);
        Assert.Equal("55", results["cholesterol_hdl"]);
        Assert.Equal("120", results["triglycerides"]);
        Assert.Equal("14.5", results["hemoglobin"]);
        Assert.Equal("7.2", results["wbc_count"]);
        Assert.Equal("5.1", results["rbc_count"]);
        Assert.Equal("250", results["platelet_count"]);
        Assert.Equal("1.0", results["creatinine"]);
        Assert.Equal("95", results["egfr"]);
    }

    [Fact]
    public void ExtractBloodWorkResults_KeysMatchPdfParserKeys()
    {

        var json = File.ReadAllText(_testBundlePath);
        var results = _parser.ExtractBloodWorkResults(json);

        var expectedKeys = new[]
        {
            "glucose_fasting", "hba1c", "cholesterol_total", "cholesterol_ldl",
            "cholesterol_hdl", "triglycerides", "hemoglobin", "wbc_count",
            "rbc_count", "platelet_count", "creatinine", "egfr"
        };

        foreach (var key in expectedKeys)
        {
            Assert.True(results.ContainsKey(key), $"Missing expected key: {key}");
        }
    }

    [Fact]
    public void ExtractAllData_ShouldReturnPatientInfo()
    {
        var json = File.ReadAllText(_testBundlePath);
        var data = _parser.ExtractAllData(json);

        _output.WriteLine("Patient info:");
        foreach (var kvp in data.PatientInfo)
            _output.WriteLine($"  {kvp.Key} => {kvp.Value}");

        Assert.Equal("PAT-2026-001234", data.PatientInfo["patient_id"]);
        Assert.Equal("John Michael Smith", data.PatientInfo["full_name"]);
        Assert.Equal("1985-03-15", data.PatientInfo["date_of_birth"]);
        Assert.Equal("Male", data.PatientInfo["gender"]);
    }

    [Fact]
    public void ExtractAllData_ShouldReturnVitalSigns()
    {
        var json = File.ReadAllText(_testBundlePath);
        var data = _parser.ExtractAllData(json);

        _output.WriteLine("Vital signs:");
        foreach (var kvp in data.VitalSigns)
            _output.WriteLine($"  {kvp.Key} => {kvp.Value}");

        Assert.True(data.VitalSigns.ContainsKey("blood_pressure_systolic"));
        Assert.True(data.VitalSigns.ContainsKey("blood_pressure_diastolic"));
        Assert.Equal("118", data.VitalSigns["blood_pressure_systolic"]);
        Assert.Equal("76", data.VitalSigns["blood_pressure_diastolic"]);
        Assert.Equal("72", data.VitalSigns["heart_rate"]);
    }

    [Fact]
    public void ExtractAllData_ShouldReturnConditions()
    {
        var json = File.ReadAllText(_testBundlePath);
        var data = _parser.ExtractAllData(json);

        _output.WriteLine($"Conditions ({data.Conditions.Count}):");
        foreach (var c in data.Conditions)
            _output.WriteLine($"  {c.Name} [{c.Status}]");

        Assert.Equal(2, data.Conditions.Count);
        Assert.Contains(data.Conditions, c => c.Name.Contains("Hypertension"));
        Assert.Contains(data.Conditions, c => c.Name.Contains("Diabetes"));
    }

    [Fact]
    public void ExtractAllData_ShouldReturnMedications()
    {
        var json = File.ReadAllText(_testBundlePath);
        var data = _parser.ExtractAllData(json);

        _output.WriteLine($"Medications ({data.Medications.Count}):");
        foreach (var m in data.Medications)
            _output.WriteLine($"  {m.Name} - {m.Dosage}");

        Assert.Equal(2, data.Medications.Count);
        Assert.Contains(data.Medications, m => m.Name.Contains("Lisinopril"));
        Assert.Contains(data.Medications, m => m.Name.Contains("Metformin"));
    }

    [Fact]
    public void ExtractBloodWorkResults_EmptyBundle_ReturnsEmptyDictionary()
    {
        var emptyBundle = """
        {
          "resourceType": "Bundle",
          "type": "collection",
          "entry": []
        }
        """;

        var results = _parser.ExtractBloodWorkResults(emptyBundle);
        Assert.Empty(results);
    }

    [Fact]
    public void ExtractBloodWorkResults_NoObservations_ReturnsEmptyDictionary()
    {
        var bundleWithPatientOnly = """
        {
          "resourceType": "Bundle",
          "type": "collection",
          "entry": [
            {
              "resource": {
                "resourceType": "Patient",
                "id": "test",
                "name": [{ "family": "Test" }]
              }
            }
          ]
        }
        """;

        var results = _parser.ExtractBloodWorkResults(bundleWithPatientOnly);
        Assert.Empty(results);
    }

    [Fact]
    public void ExtractBloodWorkResults_UnknownLoincCode_IsIgnored()
    {
        var bundleWithUnknownCode = """
        {
          "resourceType": "Bundle",
          "type": "collection",
          "entry": [
            {
              "resource": {
                "resourceType": "Observation",
                "status": "final",
                "code": {
                  "coding": [{ "system": "http://loinc.org", "code": "99999-9" }]
                },
                "valueQuantity": { "value": 42, "unit": "mg/dL" }
              }
            }
          ]
        }
        """;

        var results = _parser.ExtractBloodWorkResults(bundleWithUnknownCode);
        Assert.Empty(results);
    }
}

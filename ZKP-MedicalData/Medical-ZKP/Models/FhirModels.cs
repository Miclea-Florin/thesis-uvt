namespace Medical_ZKP.Models;

public class FhirMedicalData
{
    public Dictionary<string, string> PatientInfo { get; set; } = new();
    public Dictionary<string, string> VitalSigns { get; set; } = new();
    public Dictionary<string, string> BloodWork { get; set; } = new();
    public List<FhirConditionEntry> Conditions { get; set; } = new();
    public List<FhirMedicationEntry> Medications { get; set; } = new();
}

public class FhirConditionEntry
{
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? DiagnosedDate { get; set; }
}

public class FhirMedicationEntry
{
    public string Name { get; set; } = string.Empty;
    public string? Dosage { get; set; }
    public string? Frequency { get; set; }
}

public class FhirParseResponse
{
    public bool Success { get; set; }
    public string? SourceDescription { get; set; }
    public Dictionary<string, string> BloodWorkResults { get; set; } = new();
    public FhirMedicalData? AllData { get; set; }
}

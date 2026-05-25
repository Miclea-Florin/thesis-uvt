using System.Text.Json;
using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;
using Medical_ZKP.Models;

namespace Medical_ZKP.Services;

public class FhirParserService
{

    private static readonly Dictionary<string, string> LoincToKeyMap = new()
    {

        { "2345-7",  "glucose_fasting" },
        { "4548-4",  "hba1c" },
        { "2093-3",  "cholesterol_total" },
        { "13457-7", "cholesterol_ldl" },
        { "2089-1",  "cholesterol_ldl" },
        { "18262-6", "cholesterol_ldl" },
        { "2085-9",  "cholesterol_hdl" },
        { "2571-8",  "triglycerides" },

        { "718-7",   "hemoglobin" },
        { "6690-2",  "wbc_count" },
        { "789-8",   "rbc_count" },
        { "777-3",   "platelet_count" },

        { "2160-0",  "creatinine" },
        { "33914-3", "egfr" },
        { "62238-1", "egfr" },

        { "85354-9", "blood_pressure" },
        { "8480-6",  "blood_pressure_systolic" },
        { "8462-4",  "blood_pressure_diastolic" },
        { "8867-4",  "heart_rate" },
        { "8310-5",  "body_temperature" },
        { "9279-1",  "respiratory_rate" },
        { "2708-6",  "oxygen_saturation" },
        { "29463-7", "weight" },
        { "8302-2",  "height" },
        { "39156-5", "bmi" },
    };

    private static readonly HashSet<string> BloodWorkLoincCodes = new()
    {
        "2345-7", "4548-4", "2093-3", "13457-7", "2089-1", "18262-6",
        "2085-9", "2571-8", "718-7", "6690-2", "789-8", "777-3",
        "2160-0", "33914-3", "62238-1"
    };

    private static readonly HashSet<string> VitalSignsLoincCodes = new()
    {
        "85354-9", "8480-6", "8462-4", "8867-4", "8310-5",
        "9279-1", "2708-6", "29463-7", "8302-2", "39156-5"
    };

    public Dictionary<string, string> ExtractBloodWorkResults(string bundleJson)
    {
        var bundle = ParseBundle(bundleJson);
        return ExtractBloodWorkResults(bundle);
    }

    public Dictionary<string, string> ExtractBloodWorkResults(Bundle bundle)
    {
        var results = new Dictionary<string, string>();

        foreach (var observation in GetObservations(bundle))
        {
            var loinc = GetLoincCode(observation);
            if (loinc == null || !BloodWorkLoincCodes.Contains(loinc)) continue;
            if (!LoincToKeyMap.TryGetValue(loinc, out var key)) continue;

            var value = ExtractObservationValue(observation);
            if (value != null)
            {
                results[key] = value;
            }
        }

        return results;
    }

    public FhirMedicalData ExtractAllData(string bundleJson)
    {
        var bundle = ParseBundle(bundleJson);
        return ExtractAllData(bundle);
    }

    public FhirMedicalData ExtractAllData(Bundle bundle)
    {
        var data = new FhirMedicalData();

        var patient = bundle.Entry?
            .Select(e => e.Resource)
            .OfType<Patient>()
            .FirstOrDefault();

        if (patient != null)
        {
            data.PatientInfo = ExtractPatientInfo(patient);
        }

        foreach (var obs in GetObservations(bundle))
        {
            var loinc = GetLoincCode(obs);
            if (loinc == null) continue;

            if (loinc == "85354-9")
            {
                ExtractBloodPressureComponents(obs, data.VitalSigns);
                continue;
            }

            if (!LoincToKeyMap.TryGetValue(loinc, out var key)) continue;

            var value = ExtractObservationValue(obs);
            if (value == null) continue;

            if (BloodWorkLoincCodes.Contains(loinc))
                data.BloodWork[key] = value;
            else if (VitalSignsLoincCodes.Contains(loinc))
                data.VitalSigns[key] = value;
        }

        data.Conditions = bundle.Entry?
            .Select(e => e.Resource)
            .OfType<Condition>()
            .Select(c => new FhirConditionEntry
            {
                Name = c.Code?.Coding?.FirstOrDefault()?.Display
                       ?? c.Code?.Text
                       ?? "Unknown",
                Status = c.ClinicalStatus?.Coding?.FirstOrDefault()?.Code ?? "unknown",
                DiagnosedDate = (c.Onset as FhirDateTime)?.Value
                                ?? c.RecordedDate?.ToString()
            })
            .ToList() ?? new List<FhirConditionEntry>();

        data.Medications = bundle.Entry?
            .Select(e => e.Resource)
            .OfType<MedicationRequest>()
            .Select(m => new FhirMedicationEntry
            {
                Name = m.Medication switch
                {
                    CodeableConcept cc => cc.Coding?.FirstOrDefault()?.Display ?? cc.Text ?? "Unknown",
                    _ => "Unknown"
                },
                Dosage = m.DosageInstruction?.FirstOrDefault()?.Text,
                Frequency = m.DosageInstruction?.FirstOrDefault()?.Timing?.Code?.Text
            })
            .ToList() ?? new List<FhirMedicationEntry>();

        return data;
    }

    private static Bundle ParseBundle(string json)
    {
        var deserializer = FhirJsonDeserializer.RECOVERABLE;
        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);

        if (deserializer.TryDeserializeResource(ref reader, out var resource, out _)
            && resource is Bundle bundle)
        {
            return bundle;
        }

        throw new InvalidOperationException("Failed to deserialise the provided JSON as a FHIR R4 Bundle.");
    }

    private static IEnumerable<Observation> GetObservations(Bundle bundle)
    {
        return bundle.Entry?
            .Select(e => e.Resource)
            .OfType<Observation>() ?? Enumerable.Empty<Observation>();
    }

    private static string? GetLoincCode(Observation obs)
    {
        return obs.Code?.Coding?
            .FirstOrDefault(c => c.System == "http://loinc.org")?
            .Code;
    }

    private static string? ExtractObservationValue(Observation obs)
    {
        return obs.Value switch
        {
            Quantity qty => qty.Value?.ToString(),
            FhirString str => str.Value,
            Integer i => i.Value?.ToString(),
            FhirDecimal d => d.Value?.ToString(),
            _ => null
        };
    }

    private static void ExtractBloodPressureComponents(Observation obs, Dictionary<string, string> target)
    {
        foreach (var component in obs.Component ?? Enumerable.Empty<Observation.ComponentComponent>())
        {
            var code = component.Code?.Coding?
                .FirstOrDefault(c => c.System == "http://loinc.org")?.Code;

            if (code == null) continue;

            var val = component.Value switch
            {
                Quantity q => q.Value?.ToString(),
                _ => null
            };

            if (val == null) continue;

            if (code == "8480-6" && LoincToKeyMap.TryGetValue(code, out var sysKey))
                target[sysKey] = val;
            else if (code == "8462-4" && LoincToKeyMap.TryGetValue(code, out var diaKey))
                target[diaKey] = val;
        }
    }

    private static Dictionary<string, string> ExtractPatientInfo(Patient patient)
    {
        var info = new Dictionary<string, string>();

        var name = patient.Name?.FirstOrDefault();
        if (name != null)
        {
            var fullName = string.Join(" ", name.Given ?? Enumerable.Empty<string>());
            if (!string.IsNullOrEmpty(name.Family))
                fullName = string.IsNullOrEmpty(fullName) ? name.Family : $"{fullName} {name.Family}";
            if (!string.IsNullOrEmpty(fullName))
                info["full_name"] = fullName;
        }

        var mrn = patient.Identifier?
            .FirstOrDefault(id => id.Type?.Coding?
                .Any(c => c.Code == "MR") == true);
        if (mrn?.Value != null)
            info["patient_id"] = mrn.Value;

        if (!string.IsNullOrEmpty(patient.BirthDate))
            info["date_of_birth"] = patient.BirthDate;

        if (patient.Gender.HasValue)
            info["gender"] = patient.Gender.Value.ToString();

        var address = patient.Address?.FirstOrDefault();
        if (address != null)
        {
            var parts = new List<string>();
            if (address.Line?.Any() == true) parts.AddRange(address.Line.Where(l => l != null)!);
            if (!string.IsNullOrEmpty(address.City)) parts.Add(address.City);
            if (!string.IsNullOrEmpty(address.State)) parts.Add(address.State);
            if (!string.IsNullOrEmpty(address.PostalCode)) parts.Add(address.PostalCode);
            if (parts.Count > 0)
                info["address"] = string.Join(", ", parts);
        }

        return info;
    }
}

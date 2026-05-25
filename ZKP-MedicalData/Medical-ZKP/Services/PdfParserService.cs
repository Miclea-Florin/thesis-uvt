using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Medical_ZKP.Services;

public class PdfParserService
{

    private static readonly Dictionary<string, string> BloodWorkKeyMappings = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Glucose (Fasting)", "glucose_fasting" },
        { "HbA1c", "hba1c" },
        { "Total Cholesterol", "cholesterol_total" },
        { "LDL Cholesterol", "cholesterol_ldl" },
        { "HDL Cholesterol", "cholesterol_hdl" },
        { "Triglycerides", "triglycerides" },
        { "Hemoglobin", "hemoglobin" },
        { "White Blood Cells", "wbc_count" },
        { "Red Blood Cells", "rbc_count" },
        { "Platelet Count", "platelet_count" },
        { "Creatinine", "creatinine" },
        { "eGFR", "egfr" }
    };

    public Dictionary<string, string> ExtractBloodWorkResults(Stream pdfStream)
    {
        if (pdfStream == null || pdfStream.Length == 0)
        {
            throw new ArgumentException("PDF stream is null or empty.", nameof(pdfStream));
        }

        var results = new Dictionary<string, string>();

        using var document = PdfDocument.Open(pdfStream);

        var allWords = new List<WordInfo>();
        foreach (var page in document.GetPages())
        {
            foreach (var word in page.GetWords())
            {
                allWords.Add(new WordInfo
                {
                    Text = word.Text,
                    X = word.BoundingBox.Left,
                    Y = word.BoundingBox.Bottom,
                    Width = word.BoundingBox.Width,
                    Page = page.Number
                });
            }
        }

        var bloodWorkRows = ExtractTableRows(allWords, "BLOOD", "WORK", "RESULTS");

        foreach (var row in bloodWorkRows)
        {
            if (row.Count >= 2)
            {
                var testName = row[0];
                var value = row[1];

                var key = BloodWorkKeyMappings.TryGetValue(testName, out var mappedKey)
                    ? mappedKey
                    : testName;

                results[key] = value;
            }
        }

        return results;
    }

    public Dictionary<string, string> ExtractBloodWorkResults(byte[] pdfBytes)
    {
        using var stream = new MemoryStream(pdfBytes);
        return ExtractBloodWorkResults(stream);
    }

    public MedicalPdfData ExtractAllData(Stream pdfStream)
    {
        if (pdfStream == null || pdfStream.Length == 0)
        {
            throw new ArgumentException("PDF stream is null or empty.", nameof(pdfStream));
        }

        var result = new MedicalPdfData();

        using var document = PdfDocument.Open(pdfStream);

        var allWords = new List<WordInfo>();
        foreach (var page in document.GetPages())
        {
            foreach (var word in page.GetWords())
            {
                allWords.Add(new WordInfo
                {
                    Text = word.Text,
                    X = word.BoundingBox.Left,
                    Y = word.BoundingBox.Bottom,
                    Width = word.BoundingBox.Width,
                    Page = page.Number
                });
            }
        }

        var bloodWorkRows = ExtractTableRows(allWords, "BLOOD", "WORK", "RESULTS");
        foreach (var row in bloodWorkRows)
        {
            if (row.Count >= 2)
            {
                var testName = row[0];
                var value = row[1];
                var key = BloodWorkKeyMappings.TryGetValue(testName, out var mappedKey)
                    ? mappedKey
                    : testName;
                result.BloodWork[key] = value;
            }
        }

        var vitalRows = ExtractTableRows(allWords, "VITAL", "SIGNS");
        foreach (var row in vitalRows)
        {
            if (row.Count >= 2)
            {
                result.VitalSigns[row[0]] = row[1];
            }
        }

        var patientRows = ExtractTableRows(allWords, "PATIENT", "INFORMATION");
        foreach (var row in patientRows)
        {
            if (row.Count >= 2)
            {
                result.PatientInfo[row[0]] = row[1];
            }
        }

        return result;
    }

    public MedicalPdfData ExtractAllData(byte[] pdfBytes)
    {
        using var stream = new MemoryStream(pdfBytes);
        return ExtractAllData(stream);
    }

    private List<List<string>> ExtractTableRows(List<WordInfo> allWords, params string[] sectionHeaderWords)
    {
        var rows = new List<List<string>>();

        int sectionStartIdx = FindSectionHeader(allWords, sectionHeaderWords);
        if (sectionStartIdx == -1) return rows;

        var sectionWord = allWords[sectionStartIdx];
        double sectionY = sectionWord.Y;
        int sectionPage = sectionWord.Page;

        double nextSectionY = double.MinValue;
        int nextSectionPage = int.MaxValue;

        var sectionMarkers = new[] { "PATIENT", "VITAL", "BLOOD", "MEDICAL", "CURRENT", "DOCUMENT" };
        for (int i = sectionStartIdx + sectionHeaderWords.Length; i < allWords.Count; i++)
        {
            var word = allWords[i];
            if (sectionMarkers.Contains(word.Text.ToUpperInvariant()))
            {

                if (i + 1 < allWords.Count)
                {
                    var nextWord = allWords[i + 1].Text.ToUpperInvariant();
                    if (nextWord is "INFORMATION" or "SIGNS" or "WORK" or "CONDITIONS" or "MEDICATIONS" or "METADATA")
                    {
                        nextSectionY = word.Y;
                        nextSectionPage = word.Page;
                        break;
                    }
                }
            }
        }

        var sectionWords = allWords
            .Where(w =>
                (w.Page == sectionPage && w.Y < sectionY) ||
                (w.Page > sectionPage && w.Page < nextSectionPage) ||
                (w.Page == nextSectionPage && w.Y > nextSectionY))
            .Where(w => w.Page == sectionPage || w.Page < nextSectionPage ||
                       (w.Page == nextSectionPage && w.Y > nextSectionY))
            .OrderByDescending(w => w.Y)
            .ThenBy(w => w.X)
            .ToList();

        if (sectionWords.Count == 0) return rows;

        var rowGroups = GroupWordsByRow(sectionWords);

        bool headerSkipped = false;

        foreach (var rowWords in rowGroups)
        {

            var columns = GroupWordsIntoColumns(rowWords);

            if (columns.Count == 0) continue;

            if (!headerSkipped)
            {
                var firstCol = columns[0].ToUpperInvariant();
                if (firstCol is "TEST" or "MEASUREMENT" or "FIELD" or "CONDITION" or "MEDICATION")
                {
                    headerSkipped = true;
                    continue;
                }
            }

            if (columns.Count > 0 && columns[0].ToUpperInvariant() is "TEST" or "VALUE" or "UNIT" or "NORMAL")
            {
                continue;
            }

            rows.Add(columns);
        }

        return rows;
    }

    private int FindSectionHeader(List<WordInfo> words, string[] headerWords)
    {
        for (int i = 0; i <= words.Count - headerWords.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < headerWords.Length; j++)
            {
                if (!words[i + j].Text.Equals(headerWords[j], StringComparison.OrdinalIgnoreCase))
                {
                    match = false;
                    break;
                }
            }
            if (match) return i;
        }
        return -1;
    }

    private List<List<WordInfo>> GroupWordsByRow(List<WordInfo> words)
    {
        var rows = new List<List<WordInfo>>();
        if (words.Count == 0) return rows;

        const double yTolerance = 5.0;

        var sortedByY = words.OrderByDescending(w => w.Y).ToList();

        var currentRow = new List<WordInfo> { sortedByY[0] };
        double currentY = sortedByY[0].Y;

        for (int i = 1; i < sortedByY.Count; i++)
        {
            var word = sortedByY[i];
            if (Math.Abs(word.Y - currentY) <= yTolerance)
            {
                currentRow.Add(word);
            }
            else
            {

                rows.Add(currentRow.OrderBy(w => w.X).ToList());
                currentRow = new List<WordInfo> { word };
                currentY = word.Y;
            }
        }

        if (currentRow.Count > 0)
        {
            rows.Add(currentRow.OrderBy(w => w.X).ToList());
        }

        return rows;
    }

    private List<string> GroupWordsIntoColumns(List<WordInfo> rowWords, double[]? columnBoundaries = null)
    {
        var columns = new List<string>();
        if (rowWords.Count == 0) return columns;

        var sorted = rowWords.OrderBy(w => w.X).ToList();

        if (columnBoundaries != null && columnBoundaries.Length > 0)
        {
            return GroupWordsUsingBoundaries(sorted, columnBoundaries);
        }

        const double columnGapThreshold = 15.0;

        var currentColumn = new List<string> { sorted[0].Text };
        double lastX = sorted[0].X + sorted[0].Width;

        for (int i = 1; i < sorted.Count; i++)
        {
            var word = sorted[i];
            double gap = word.X - lastX;

            if (gap > columnGapThreshold)
            {

                columns.Add(string.Join(" ", currentColumn));
                currentColumn = new List<string> { word.Text };
            }
            else
            {

                currentColumn.Add(word.Text);
            }

            lastX = word.X + word.Width;
        }

        if (currentColumn.Count > 0)
        {
            columns.Add(string.Join(" ", currentColumn));
        }

        return columns;
    }

    private List<string> GroupWordsUsingBoundaries(List<WordInfo> sortedWords, double[] boundaries)
    {
        var columns = new List<List<string>>();
        for (int i = 0; i < boundaries.Length; i++)
        {
            columns.Add(new List<string>());
        }

        foreach (var word in sortedWords)
        {

            int colIdx = 0;
            for (int i = 1; i < boundaries.Length; i++)
            {
                if (word.X >= boundaries[i] - 10)
                {
                    colIdx = i;
                }
            }
            columns[colIdx].Add(word.Text);
        }

        return columns.Select(c => string.Join(" ", c)).ToList();
    }

    private class WordInfo
    {
        public string Text { get; set; } = "";
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public int Page { get; set; }
    }
}

public class MedicalPdfData
{
    public Dictionary<string, string> PatientInfo { get; set; } = new();
    public Dictionary<string, string> VitalSigns { get; set; } = new();
    public Dictionary<string, string> BloodWork { get; set; } = new();
    public List<Dictionary<string, string>> Conditions { get; set; } = new();
    public List<Dictionary<string, string>> Medications { get; set; } = new();
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ThresholdLens;

public sealed record ThresholdResult(double Threshold, int TruePositive, int FalsePositive, int TrueNegative, int FalseNegative, double? Precision, double? Recall, double? F1, double? Specificity, double? FalsePositiveRate);
public sealed record Report(int SchemaVersion, string InputSha256, int Rows, string PositiveRule, ThresholdResult[] Thresholds);

public static class App
{
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args is ["--help"] or ["-h"])
        {
            output.WriteLine("threshold-lens INPUT.jsonl --thresholds 0,0.5,1\nCompare binary prediction thresholds on labeled probabilities. Exit 0: report, 2: invalid input.");
            return 0;
        }
        try
        {
            if (args.Length != 3 || args[1] != "--thresholds" || string.IsNullOrWhiteSpace(args[0])) throw new InvalidDataException("Expected INPUT.jsonl --thresholds comma-separated-values.");
            var parts = args[2].Split(',');
            if (parts.Length is < 1 or > 100) throw new InvalidDataException("Specify 1 to 100 thresholds.");
            var thresholds = parts.Select(s =>
            {
                if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value) || value is < 0 or > 1)
                    throw new InvalidDataException("Thresholds must be finite values in [0,1] using invariant decimal notation.");
                return value;
            }).ToArray();
            if (thresholds.Distinct().Count() != thresholds.Length) throw new InvalidDataException("Thresholds must be distinct.");
            var report = Analyze(args[0], thresholds);
            output.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));
            return 0;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException or UnauthorizedAccessException or DecoderFallbackException or ArgumentException or InvalidOperationException)
        {
            error.WriteLine(ex is InvalidDataException ? ex.Message : "Invalid JSONL, encoding or file access.");
            return 2;
        }
    }

    public static Report Analyze(string path, double[] thresholds)
    {
        if (thresholds.Length is < 1 or > 100 || thresholds.Any(t => !double.IsFinite(t) || t is < 0 or > 1) || thresholds.Distinct().Count() != thresholds.Length)
            throw new InvalidDataException("Thresholds must be distinct finite values in [0,1].");
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        const int maxBytes = 32 * 1024 * 1024;
        if (file.Length > maxBytes) throw new InvalidDataException("Input exceeds 32 MiB.");
        using var memory = new MemoryStream(); var buffer = new byte[8192]; int n;
        while ((n = file.Read(buffer)) > 0) { if (memory.Length + n > maxBytes) throw new InvalidDataException("Input exceeds 32 MiB."); memory.Write(buffer, 0, n); }
        var bytes = memory.ToArray();
        var text = new UTF8Encoding(false, true).GetString(bytes);
        if (text.StartsWith('\uFEFF')) text = text[1..];
        using var reader = new StringReader(text);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<(double Probability, bool Label)>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (rows.Count >= 100_000 || line.Length > 1024 * 1024) throw new InvalidDataException("Input exceeds row or line limit.");
            using var json = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 8 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Each line must be an object.");
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in json.RootElement.EnumerateObject())
                if (field.Name is not ("id" or "probability" or "label") || !fields.TryAdd(field.Name, field.Value)) throw new InvalidDataException("Unknown or duplicate property.");
            if (!fields.TryGetValue("id", out var id) || id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 and <= 256 } name || string.IsNullOrWhiteSpace(name) || !ids.Add(name)) throw new InvalidDataException("IDs must be unique nonblank strings at most 256 characters.");
            if (!fields.TryGetValue("probability", out var prob) || prob.ValueKind != JsonValueKind.Number || !prob.TryGetDouble(out var value) || !double.IsFinite(value) || value is < 0 or > 1) throw new InvalidDataException("Probability must be finite in [0,1].");
            if (!fields.TryGetValue("label", out var label) || label.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new InvalidDataException("Label must be a boolean.");
            rows.Add((value, label.GetBoolean()));
        }
        if (rows.Count == 0) throw new InvalidDataException("Input is empty.");
        var results = thresholds.Select(threshold =>
        {
            int tp = 0, fp = 0, tn = 0, fn = 0;
            foreach (var row in rows)
                if (row.Probability >= threshold) { if (row.Label) tp++; else fp++; }
                else { if (row.Label) fn++; else tn++; }
            double? precision = tp + fp == 0 ? null : (double)tp / (tp + fp);
            double? recall = tp + fn == 0 ? null : (double)tp / (tp + fn);
            double? f1 = 2 * tp + fp + fn == 0 ? null : (double)(2 * tp) / (2 * tp + fp + fn);
            double? specificity = tn + fp == 0 ? null : (double)tn / (tn + fp);
            double? falsePositiveRate = tn + fp == 0 ? null : (double)fp / (tn + fp);
            return new ThresholdResult(threshold, tp, fp, tn, fn, precision, recall, f1, specificity, falsePositiveRate);
        }).ToArray();
        return new Report(1, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), rows.Count, "probability >= threshold", results);
    }
}

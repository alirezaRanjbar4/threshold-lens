using System.Text.Json;
using ThresholdLens;

namespace Tests;

public sealed class ThresholdTests
{
    [Fact]
    public void UnsortedThresholdsMatchIndependentCountsIncludingTies()
    {
        var path = Path.GetTempFileName();
        try
        {
            var rows = Enumerable.Range(0, 301).Select(i =>
                new { id = $"case-{i}", probability = (i % 101) / 100.0, label = i % 3 == 0 }).ToArray();
            File.WriteAllLines(path, rows.Select(row => JsonSerializer.Serialize(row)));
            var thresholds = Enumerable.Range(1, 100).Select(i => (i * 37 % 101) / 100.0).ToArray();
            var original = thresholds.ToArray();
            var report = App.Analyze(path, thresholds);
            Assert.Equal(original, thresholds);
            Assert.Equal(original, report.Thresholds.Select(t => t.Threshold));
            foreach (var t in report.Thresholds)
            {
                Assert.Equal(rows.Count(r => r.label && r.probability >= t.Threshold), t.TruePositive);
                Assert.Equal(rows.Count(r => !r.label && r.probability >= t.Threshold), t.FalsePositive);
                Assert.Equal(rows.Count(r => r.label && r.probability < t.Threshold), t.FalseNegative);
                Assert.Equal(rows.Count(r => !r.label && r.probability < t.Threshold), t.TrueNegative);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void IncludesBothProbabilityEndpointsAtMatchingThresholds()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"id\":\"zero-positive\",\"probability\":0,\"label\":true}\n{\"id\":\"one-positive\",\"probability\":1,\"label\":true}\n{\"id\":\"one-negative\",\"probability\":1,\"label\":false}\n");
            var report = App.Analyze(path, [0, 1]);

            Assert.Equal((2, 1, 0, 0), (report.Thresholds[0].TruePositive, report.Thresholds[0].FalsePositive, report.Thresholds[0].TrueNegative, report.Thresholds[0].FalseNegative));
            Assert.Equal((1, 1, 0, 1), (report.Thresholds[1].TruePositive, report.Thresholds[1].FalsePositive, report.Thresholds[1].TrueNegative, report.Thresholds[1].FalseNegative));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ReportsHandComputedCountsAndEqualityWithoutChangingInput()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"id\":\"a\",\"probability\":0.5,\"label\":true}\n{\"id\":\"b\",\"probability\":0.8,\"label\":false}\n{\"id\":\"c\",\"probability\":0.2,\"label\":false}\n");
            var bytes = File.ReadAllBytes(path);
            var r = App.Analyze(path, [0.5, 1]);
            Assert.Equal(3, r.Rows); Assert.Equal("probability >= threshold", r.PositiveRule);
            var a = r.Thresholds[0];
            Assert.Equal((1, 1, 1, 0), (a.TruePositive, a.FalsePositive, a.TrueNegative, a.FalseNegative));
            Assert.Equal(0.5, a.Precision); Assert.Equal(1, a.Recall); Assert.Equal(2.0 / 3, a.F1);
            Assert.Equal(0.5, a.Specificity); Assert.Equal(0.5, a.FalsePositiveRate);
            Assert.Null(r.Thresholds[1].Precision); Assert.Equal(0, r.Thresholds[1].Recall); Assert.Equal(0, r.Thresholds[1].F1);
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void NoNegativeLabelsProducesUndefinedSpecificityAndFalsePositiveRate()
    {
        var path = Path.GetTempFileName();
        try { File.WriteAllText(path, "{\"id\":\"a\",\"probability\":0.7,\"label\":true}\n"); var r = App.Analyze(path, [0.5]).Thresholds[0]; Assert.Null(r.Specificity); Assert.Null(r.FalsePositiveRate); }
        finally { File.Delete(path); }
    }

    [Fact]
    public void NoPositiveLabelsProducesUndefinedRecallAndF1WhenNoPredictions()
    {
        var path = Path.GetTempFileName();
        try { File.WriteAllText(path, "{\"id\":\"a\",\"probability\":0,\"label\":false}\n"); var r = App.Analyze(path, [1]).Thresholds[0]; Assert.Null(r.Recall); Assert.Null(r.F1); }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("0.5,0.5")]
    public void InvalidThresholdEmitsNoJson(string threshold)
    {
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(2, App.Run(["missing", "--thresholds", threshold], output, error)); Assert.Empty(output.ToString()); Assert.NotEmpty(error.ToString());
    }

    [Fact]
    public void BadInputHasNoPartialReport()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "{\"id\":\"a\",\"probability\":0.5,\"label\":true}\n{\"id\":\"a\",\"probability\":0.8,\"label\":false}\n");
            using var output = new StringWriter(); using var error = new StringWriter();
            Assert.Equal(2, App.Run([path, "--thresholds", "0.5"], output, error)); Assert.Empty(output.ToString()); Assert.NotEmpty(error.ToString());
        }
        finally { File.Delete(path); }
    }
}

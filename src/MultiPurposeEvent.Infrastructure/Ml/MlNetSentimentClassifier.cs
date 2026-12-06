using Microsoft.ML;
using Microsoft.ML.Data;
using MultiPurposeEvent.Application.Abstractions;

namespace MultiPurposeEvent.Infrastructure.Ml;

public sealed class SentimentRow
{
    public string Text { get; set; } = "";
    public string Label { get; set; } = "";
}

public sealed class SentimentPrediction
{
    [ColumnName("PredictedLabel")] public string Label { get; set; } = "";
    public float[] Score { get; set; } = [];
}

/// <summary>
/// "LLM labels, ML.NET learns": the LLM-analysed feedback becomes training data for a small local model
/// that classifies sentiment for free, offline, in milliseconds.
/// </summary>
public sealed class MlNetSentimentClassifier(SentimentModelStore store, IFeedbackRepository feedback) : ISentimentClassifier
{
    private const int MinRows = 30;

    public async Task<ModelMetrics> TrainAsync(CancellationToken ct)
    {
        var rows = (await feedback.LabelledAsync(5000, ct))
            .Select(f => new SentimentRow { Text = f.Text, Label = f.Sentiment.ToString() })
            .ToList();

        if (rows.Count < MinRows)
            throw new InvalidOperationException($"Need at least {MinRows} analysed feedback rows to train; found {rows.Count}.");
        if (rows.Select(r => r.Label).Distinct().Count() < 2)
            throw new InvalidOperationException("Need at least two different sentiment labels to train.");

        var ml = store.Ml;
        var data = ml.Data.LoadFromEnumerable(rows);
        var split = ml.Data.TrainTestSplit(data, testFraction: 0.2, seed: 1);

        var pipeline = ml.Transforms.Conversion.MapValueToKey("Label")
            .Append(ml.Transforms.Text.FeaturizeText("Features", nameof(SentimentRow.Text)))
            .Append(ml.MulticlassClassification.Trainers.SdcaMaximumEntropy("Label", "Features"))
            .Append(ml.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        // 1) Evaluate honestly on data the model has not seen.
        var evalModel = await Task.Run(() => pipeline.Fit(split.TrainSet), ct);
        var engine = ml.Model.CreatePredictionEngine<SentimentRow, SentimentPrediction>(evalModel);
        var testRows = ml.Data.CreateEnumerable<SentimentRow>(split.TestSet, reuseRowObject: false).ToList();
        var trainCount = ml.Data.CreateEnumerable<SentimentRow>(split.TrainSet, reuseRowObject: false).Count();

        var correct = testRows.Count(r => engine.Predict(new SentimentRow { Text = r.Text }).Label == r.Label);
        var accuracy = testRows.Count == 0 ? 0 : correct / (double)testRows.Count;
        var baseline = testRows.Count == 0 ? 0 : testRows.GroupBy(r => r.Label).Max(g => g.Count()) / (double)testRows.Count;

        // 2) Retrain on everything for the model we actually serve.
        var finalModel = await Task.Run(() => pipeline.Fit(data), ct);
        store.Set(finalModel, data.Schema);

        return new ModelMetrics(trainCount, testRows.Count, Math.Round(accuracy, 3), Math.Round(baseline, 3));
    }

    public LocalSentiment? Predict(string text)
    {
        var model = store.Get();
        if (model is null) return null;

        // PredictionEngine is not thread-safe: create one per call (use PredictionEnginePool at scale).
        var engine = store.Ml.Model.CreatePredictionEngine<SentimentRow, SentimentPrediction>(model);
        var p = engine.Predict(new SentimentRow { Text = text });
        return new LocalSentiment(p.Label, p.Score.Length == 0 ? 0 : Math.Round(p.Score.Max(), 3));
    }
}

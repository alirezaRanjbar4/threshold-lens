# Threshold Lens

Threshold Lens compares caller-selected cutoffs for binary classification predictions. It reads a labeled probability JSONL file and emits aggregate confusion counts and metrics for each threshold. It is an offline .NET 10 command line tool; it does not train a model or select a threshold for you.

Threshold Lens is an offline .NET 10 command line tool. Version 0.1.0 is distributed as a package attached to the [GitHub Release](https://github.com/alirezaRanjbar4/threshold-lens/releases/tag/v0.1.0); it is not published to NuGet.

## Install the released tool

Download `ThresholdLens.Tool.0.1.0.nupkg` from the [v0.1.0 GitHub Release](https://github.com/alirezaRanjbar4/threshold-lens/releases/tag/v0.1.0). In the directory containing the package, install and run it with the .NET 10 SDK:

```sh
dotnet tool install ThresholdLens.Tool --global --add-source . --version 0.1.0
threshold-lens predictions.jsonl --thresholds 0.5,1
```

Remove the global tool with `dotnet tool uninstall ThresholdLens.Tool --global`.

You can also build and run the tool from source as shown below.

## Run from source

Requires the .NET 10 SDK.

```sh
dotnet run --project src/Cli -- examples/predictions.jsonl --thresholds 0.5,1
```

The positive prediction rule is `probability >= threshold`. For the included example, threshold `0.5` yields TP=1, FP=1, TN=1, FN=0; precision=0.5, recall=1, F1=0.6667, specificity=0.5, and false-positive rate=0.5. At threshold `1`, no row is positive: precision is `null`, recall is 0, specificity is 1, and false-positive rate is 0.

## Input and output

Each UTF-8 JSONL line must be an object with exactly these properties:

```json
{"id":"row-1","probability":0.72,"label":true}
```

`id` must be a unique, nonblank string; `probability` must be finite and in `[0,1]`; `label` must be a JSON boolean. The CLI accepts 1–100 distinct, finite thresholds in `[0,1]`, using invariant decimal notation.

The JSON report includes schema version, row count, the positive rule, SHA-256 of the exact input bytes, and per-threshold confusion counts and metrics. It does not include IDs or individual predictions. Inputs are opened read-only and are never modified. Exit code 0 means a report was written; invalid arguments, data, encoding or file access return 2 and do not emit a partial report. A class-conditional metric is `null` when its denominator is zero; null means undefined, not zero.

Limits are 32 MiB per file, 100,000 rows, 1 Mi UTF-16 characters per line, and 100 thresholds. Oversized or invalid input is rejected.

### Comparing many thresholds

```sh
dotnet run --project src/Cli -- examples/predictions.jsonl --thresholds 0.9,0.2,0.5
```

The report preserves the requested order. A probability equal to a threshold counts as positive. The source implementation uses binary search once per row and cumulative counts for all thresholds. It retains the bounded input snapshot and unique IDs, with no second list of probabilities and labels.

## Interpretation and privacy

Choose thresholds using validation data, then estimate final performance on an independent held-out test set. This tool cannot check dataset independence. Precision depends on class prevalence, and metrics should be interpreted against the costs of false positives and false negatives. Aggregate counts and an input hash can still be sensitive; review output and data handling before sharing them.

Threshold Lens does not optimize thresholds, calibrate probabilities, compute confidence intervals, train models, or recommend an operating point. For broader workflows, see [scikit-learn threshold tuning](https://scikit-learn.org/stable/modules/classification_threshold.html) and [ML.NET classification metrics](https://learn.microsoft.com/en-us/dotnet/machine-learning/resources/metrics).

## License

Threshold Lens is licensed under the [MIT License](LICENSE).

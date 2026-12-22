using Avalonia.Controls;
using Avalonia.Layout;
using QueueLab.Core.Services;
using QueueLab.Core.Statistics;
using QueueLab.Desktop.Ui;

namespace QueueLab.Desktop.Pages;

/// <summary>Independent replications with confidence intervals.</summary>
internal sealed class ReplicationsPage : PageBase
{
    private static readonly string[] ChartedMetrics =
    {
        "average_waiting_time",
        "average_system_time",
        "average_number_in_queue",
        "utilization",
    };

    private readonly ComboBox _type;
    private readonly TextBox _lambda;
    private readonly TextBox _mu;
    private readonly TextBox _servers;
    private readonly StackPanel _serversField;
    private readonly TextBox _customers;
    private readonly TextBox _replications;
    private readonly TextBox _confidence;
    private readonly DistributionPicker _arrival;
    private readonly DistributionPicker _service;
    private readonly TextBox _seed;
    private readonly ActionButton _run;
    private readonly ContentControl _results = new ContentControl();

    public ReplicationsPage()
    {
        Body.Children.Add(Widgets.PageHeader(
            "Statistical output analysis",
            "Replications",
            "Run independent replications and estimate each metric with a confidence interval."));

        _type = Widgets.Combo(new[] { "Single-server", "Multi-server" });
        _lambda = Widgets.Input("0.5");
        _mu = Widgets.Input("1");
        _servers = Widgets.Input("2");
        _customers = Widgets.Input("100");
        _replications = Widgets.Input("30");
        _confidence = Widgets.Input("0.95");
        _arrival = new DistributionPicker("Arrival distribution");
        _service = new DistributionPicker("Service distribution");
        _seed = Widgets.Input("42");

        _serversField = Widgets.Field("Servers c", _servers);
        _serversField.IsVisible = false;
        _type.SelectionChanged += (sender, e) => _serversField.IsVisible = _type.SelectedIndex == 1;

        _run = new ActionButton("Run replications");
        _run.HorizontalAlignment = HorizontalAlignment.Stretch;
        _run.Clicked += (sender, e) => Run();

        Control form = Widgets.Panel(
            "Experiment",
            null,
            FormStack(
                Widgets.Field("Simulation type", _type),
                RateField("Arrival rate λ", _lambda),
                RateField("Service rate μ", _mu),
                _serversField,
                Widgets.Field("Customers per replication", _customers),
                Widgets.Field("Replications", _replications),
                Widgets.Field("Confidence level", _confidence, "e.g. 0.90, 0.95, 0.99"),
                _arrival.Field,
                _service.Field,
                Widgets.Field("Base seed", _seed),
                _run));

        _results.Content = Widgets.EmptyState(
            "No replications yet",
            "Configure the experiment and press “Run replications” to get means and confidence intervals.");
        Body.Children.Add(TwoColumns(form, _results));
    }

    private static StackPanel RateField(string label, TextBox box)
    {
        TimeUnits.BindRate(box);
        StackPanel field = Widgets.Field(label, box);
        TimeUnits.BindText((TextBlock)field.Children[0], () => label + " (per " + TimeUnits.Short + ")");
        return field;
    }

    private async void Run()
    {
        _run.Enabled = false;
        _run.Text = "Running…";
        try
        {
            string type = _type.SelectedIndex == 1 ? "multi_server" : "single_server";
            double lambda = TimeUnits.ToPerMinute(Inputs.PositiveNumber(_lambda.Text, "Arrival rate"));
            double mu = TimeUnits.ToPerMinute(Inputs.PositiveNumber(_mu.Text, "Service rate"));
            int servers = _type.SelectedIndex == 1 ? Inputs.PositiveInt(_servers.Text, "Servers", Inputs.MaxServers) : 1;
            int customers = Inputs.PositiveInt(_customers.Text, "Customers per replication", Inputs.MaxCustomers);
            int replications = Inputs.PositiveInt(_replications.Text, "Replications", ReplicationService.MaxReplications);
            double confidence = Inputs.ConfidenceLevel(_confidence.Text);
            long? seed = Inputs.OptionalLongSeed(_seed.Text);
            object arrival = _arrival.Build().ToJsonValue();
            object service = _service.Build().ToJsonValue();

            ReplicationResult result = await Task.Run(() => ReplicationService.Run(
                type, customers, lambda, mu, replications, servers, arrival, service, seed, confidence));

            ShowLive(_results, () => Build(result));
        }
        catch (Exception error)
        {
            Show(_results, Widgets.ErrorBox(error.Message));
        }
        finally
        {
            _run.Enabled = true;
            _run.Text = "Run replications";
        }
    }

    private static Control Build(ReplicationResult result)
    {
        StackPanel root = new StackPanel { Spacing = 16 };
        ReplicationSummary summary = result.Summary;

        List<string[]> rows = new List<string[]>();
        foreach (KeyValuePair<string, MetricSummary?> pair in summary.Metrics)
        {
            MetricSummary? m = pair.Value;
            if (m == null)
            {
                continue;
            }

            rows.Add(new[]
            {
                TimeUnits.MetricLabel(pair.Key),
                Fmt.Num(Scale(pair.Key, m.Mean), TimeUnits.Decimals(4)),
                Fmt.Num(Scale(pair.Key, m.StandardDeviation), TimeUnits.Decimals(4)),
                Fmt.Num(Scale(pair.Key, m.Lower), TimeUnits.Decimals(4)),
                Fmt.Num(Scale(pair.Key, m.Upper), TimeUnits.Decimals(4)),
                Fmt.Num(Scale(pair.Key, m.MarginOfError), TimeUnits.Decimals(4)),
            });
        }

        root.Children.Add(Widgets.Panel(
            Math.Round(summary.ConfidenceLevel * 100).ToString("F0") + "% confidence intervals",
            summary.ReplicationCount + " replications × " + result.CustomerCountPerReplication + " customers",
            Widgets.Table(new[] { "Metric", "Mean", "Std. dev", "Lower", "Upper", "± Margin" }, rows, 50, 300)));

        foreach (string metric in ChartedMetrics)
        {
            MetricSummary? m;
            if (!summary.Metrics.TryGetValue(metric, out m) || m == null)
            {
                continue;
            }

            double[] x = new double[result.Replications.Count];
            double[] y = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                x[i] = result.Replications[i].Replication;
                y[i] = TimeUnits.Metric(metric, ValueOf(result.Replications[i], metric));
            }

            List<ChartSeries> series = new List<ChartSeries>
            {
                new ChartSeries("Replication", AppColors.Chart1Color, x, y) { Dots = true, Thickness = 1.4 },
                new ChartSeries("Mean", AppColors.Chart2Color, new[] { x[0], x[x.Length - 1] }, new[] { TimeUnits.Metric(metric, m.Mean), TimeUnits.Metric(metric, m.Mean) }) { Dashed = true, Thickness = 1.6 },
            };

            if (m.Lower.HasValue && m.Upper.HasValue)
            {
                series.Add(new ChartSeries("CI bounds", AppColors.Chart3Color, new[] { x[0], x[x.Length - 1] }, new[] { TimeUnits.Metric(metric, m.Lower.Value), TimeUnits.Metric(metric, m.Lower.Value) }) { Dashed = true, Thickness = 1.0 });
                series.Add(new ChartSeries(string.Empty, AppColors.Chart3Color, new[] { x[0], x[x.Length - 1] }, new[] { TimeUnits.Metric(metric, m.Upper.Value), TimeUnits.Metric(metric, m.Upper.Value) }) { Dashed = true, Thickness = 1.0 });
            }

            XYChart chart = new XYChart();
            chart.SetData(series, "Replication #", false);
            root.Children.Add(Widgets.Panel(
                TimeUnits.MetricLabel(metric) + " across replications",
                "Each replication with the mean and confidence-interval bounds",
                chart));
        }

        return root;
    }

    private static double? Scale(string key, double? value)
    {
        return value.HasValue ? TimeUnits.Metric(key, value.Value) : null;
    }

    private static double ValueOf(ReplicationRun run, string metric)
    {
        switch (metric)
        {
            case "average_waiting_time":
                return run.AverageWaitingTime ?? 0.0;
            case "average_system_time":
                return run.AverageSystemTime ?? 0.0;
            case "average_number_in_queue":
                return run.AverageNumberInQueue ?? 0.0;
            case "average_number_in_system":
                return run.AverageNumberInSystem ?? 0.0;
            case "utilization":
                return run.Utilization ?? 0.0;
            default:
                return run.Throughput ?? 0.0;
        }
    }
}

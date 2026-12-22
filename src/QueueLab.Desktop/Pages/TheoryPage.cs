using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using QueueLab.Core.Common;
using QueueLab.Core.Queueing;
using QueueLab.Desktop.Ui;

namespace QueueLab.Desktop.Pages;

/// <summary>Analytical queueing-model calculators (M/M/1, M/M/c, M/G/1, G/G/c, finite capacity, ...).</summary>
internal sealed class TheoryPage : PageBase
{
    private enum Kind
    {
        Mm1,
        Mmc,
        MmInf,
        Mm1K,
        MmcK,
        ErlangB,
        MmcN,
        Mg1,
        Md1,
        Mek1,
        Mgc,
        Gm1,
        Gg1,
        Ggc,
        Priority,
    }

    private static readonly Kind[] Kinds = new[]
    {
        Kind.Mm1, Kind.Mmc, Kind.MmInf, Kind.Mm1K, Kind.MmcK, Kind.ErlangB, Kind.MmcN,
        Kind.Mg1, Kind.Md1, Kind.Mek1, Kind.Mgc, Kind.Gm1, Kind.Gg1, Kind.Ggc, Kind.Priority,
    };

    private static readonly string[] Labels = new[]
    {
        "M/M/1 (single server)",
        "M/M/c (multi-server)",
        "M/M/∞ (infinite servers)",
        "M/M/1/K (finite capacity)",
        "M/M/c/K (multi-server, finite capacity)",
        "M/M/c/c (Erlang B loss system)",
        "M/M/c//N (finite population)",
        "M/G/1 (general service, exact)",
        "M/D/1 (deterministic service)",
        "M/Ek/1 (Erlang service)",
        "M/G/c (general service, approx.)",
        "G/M/1 (renewal arrivals, exact)",
        "G/G/1 (approximation)",
        "G/G/c (approximation)",
        "Priority queue (M/M, M/G, G/G)",
    };

    private readonly ComboBox _model;
    private readonly ComboBox _arrivalDistribution;
    private readonly TextBox _lambda;
    private readonly TextBox _mu;
    private readonly TextBox _servers;
    private readonly TextBox _capacity;
    private readonly TextBox _population;
    private readonly TextBox _arrivalScv;
    private readonly TextBox _serviceScv;
    private readonly TextBox _phases;
    private readonly TextBox _classes;
    private readonly ComboBox _discipline;

    private readonly TextBlock _lambdaLabel;
    private readonly TextBlock _muLabel;
    private readonly StackPanel _arrivalDistributionField;
    private readonly StackPanel _serversField;
    private readonly StackPanel _capacityField;
    private readonly StackPanel _populationField;
    private readonly StackPanel _arrivalScvField;
    private readonly StackPanel _serviceScvField;
    private readonly StackPanel _phasesField;
    private readonly StackPanel _lambdaField;
    private readonly StackPanel _muField;
    private readonly StackPanel _classesField;
    private readonly StackPanel _disciplineField;

    private readonly ActionButton _compute;
    private readonly ContentControl _results = new ContentControl();

    public TheoryPage()
    {
        Body.Children.Add(Widgets.PageHeader(
            "Analytical models",
            "Queueing Theory",
            "Steady-state formulas for Markovian, general-service and general-arrival queues — use them to validate your simulations."));

        _model = Widgets.Combo(Labels);
        _arrivalDistribution = Widgets.Combo(new[] { "Exponential (Poisson)", "Deterministic", "Erlang-k" });
        _lambda = Widgets.Input("0.8");
        _mu = Widgets.Input("1");
        _servers = Widgets.Input("2");
        _capacity = Widgets.Input("5");
        _population = Widgets.Input("5");
        _arrivalScv = Widgets.Input("1");
        _serviceScv = Widgets.Input("1");
        _phases = Widgets.Input("2");
        _classes = Widgets.Input("0.5, 1\n0.5, 1\n0.4, 1");
        _classes.AcceptsReturn = true;
        _classes.Height = 130;
        _discipline = Widgets.Combo(new[] { "Non-preemptive", "Preemptive-resume" });

        _lambdaField = MakeField("Arrival rate λ", _lambda, null, out _lambdaLabel);
        _muField = MakeField("Service rate μ", _mu, null, out _muLabel);
        TextBlock unused;
        _arrivalDistributionField = MakeField("Inter-arrival times", _arrivalDistribution, null, out unused);
        _serversField = MakeField("Servers c", _servers, null, out unused);
        _capacityField = MakeField("Capacity K (customers in system)", _capacity, "Includes the customers in service.", out unused);
        _populationField = MakeField("Population N (sources)", _population, null, out unused);
        _arrivalScvField = MakeField("Arrival variability (SCV, ca²)", _arrivalScv, "Squared coefficient of variation: 1 = exponential, 0 = deterministic, 1/k = Erlang-k.", out unused);
        _serviceScvField = MakeField("Service variability (SCV, cs²)", _serviceScv, "Squared coefficient of variation: 1 = exponential, 0 = deterministic, 1/k = Erlang-k.", out unused);
        _phasesField = MakeField("Erlang phases k", _phases, null, out unused);
        _disciplineField = MakeField("Priority discipline", _discipline, null, out unused);
        _classesField = MakeField(
            "Priority classes (highest first)",
            _classes,
            "One class per line: arrival rate, service rate, then optionally arrival SCV and service SCV (default 1 and 1 = M/M).",
            out unused);

        TimeUnits.BindRate(_lambda);
        TimeUnits.BindRate(_mu);
        TimeUnits.Changed += () =>
        {
            // In each class line only the first two numbers are rates; the SCVs have no unit.
            _classes.Text = string.Join("\n", (_classes.Text ?? string.Empty).Split('\n').Select(line =>
            {
                string[] parts = line.Split(new[] { ',', ';', ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length && i < 2; i++)
                {
                    parts[i] = TimeUnits.ConvertRateText(parts[i], TimeUnits.Hours);
                }

                return string.Join(", ", parts);
            }));
            UpdateFields();
        };

        _model.SelectionChanged += (sender, e) => UpdateFields();
        _arrivalDistribution.SelectionChanged += (sender, e) => UpdateFields();

        _compute = new ActionButton("Compute");
        _compute.HorizontalAlignment = HorizontalAlignment.Stretch;
        _compute.Clicked += (sender, e) => Compute();

        Control form = Widgets.Panel(
            "Model",
            null,
            FormStack(
                Widgets.Field("Model", _model),
                _lambdaField,
                _muField,
                _arrivalDistributionField,
                _serversField,
                _capacityField,
                _populationField,
                _arrivalScvField,
                _serviceScvField,
                _phasesField,
                _disciplineField,
                _classesField,
                _compute));

        _results.Content = Widgets.EmptyState("Nothing computed yet", "Choose a model, enter its parameters, and press “Compute”.");
        Body.Children.Add(TwoColumns(form, _results));

        UpdateFields();
    }

    private static StackPanel MakeField(string label, Control input, string? hint, out TextBlock labelBlock)
    {
        StackPanel stack = Widgets.Field(label, input, hint);
        labelBlock = (TextBlock)stack.Children[0];
        return stack;
    }

    private Kind CurrentKind
    {
        get
        {
            int index = _model.SelectedIndex;
            return Kinds[index < 0 ? 0 : index];
        }
    }

    /// <summary>Shows only the inputs that the selected model uses.</summary>
    private void UpdateFields()
    {
        Kind kind = CurrentKind;

        bool isPriority = kind == Kind.Priority;
        bool hasServers = kind == Kind.Mmc || kind == Kind.MmcK || kind == Kind.ErlangB
            || kind == Kind.MmcN || kind == Kind.Mgc || kind == Kind.Ggc || isPriority;
        bool perServerRate = hasServers || kind == Kind.MmInf;

        _serversField.IsVisible = hasServers;
        _lambdaField.IsVisible = !isPriority;
        _muField.IsVisible = !isPriority;
        _disciplineField.IsVisible = isPriority;
        _classesField.IsVisible = isPriority;
        _capacityField.IsVisible = kind == Kind.Mm1K || kind == Kind.MmcK;
        _populationField.IsVisible = kind == Kind.MmcN;
        _arrivalScvField.IsVisible = kind == Kind.Gg1 || kind == Kind.Ggc;
        _serviceScvField.IsVisible = kind == Kind.Mg1 || kind == Kind.Mgc || kind == Kind.Gg1 || kind == Kind.Ggc;
        _arrivalDistributionField.IsVisible = kind == Kind.Gm1;
        _phasesField.IsVisible = kind == Kind.Mek1 || (kind == Kind.Gm1 && _arrivalDistribution.SelectedIndex == 2);

        _lambdaLabel.Text = (kind == Kind.MmcN ? "Arrival rate λ per source" : "Arrival rate λ") + " (per " + TimeUnits.Short + ")";
        _muLabel.Text = (perServerRate ? "Service rate μ per server" : "Service rate μ") + " (per " + TimeUnits.Short + ")";
    }

    private void Compute()
    {
        try
        {
            Kind kind = CurrentKind;
            if (kind == Kind.Priority)
            {
                PriorityDiscipline discipline = _discipline.SelectedIndex == 1
                    ? PriorityDiscipline.PreemptiveResume
                    : PriorityDiscipline.NonPreemptive;
                QueueModelResult priority = new PriorityQueueModel(Servers(), discipline, ParseClasses()).Calculate();
                ShowLive(_results, () => Build(priority));
                return;
            }

            double lambda = TimeUnits.ToPerMinute(Inputs.PositiveNumber(_lambda.Text, kind == Kind.MmcN ? "Arrival rate per source" : "Arrival rate"));
            double mu = TimeUnits.ToPerMinute(Inputs.PositiveNumber(_mu.Text, "Service rate"));

            QueueModelResult result;
            switch (kind)
            {
                case Kind.Mmc:
                    result = new MMCQueue(lambda, mu, Servers()).Calculate();
                    break;
                case Kind.MmInf:
                    result = new MMInfQueue(lambda, mu).Calculate();
                    break;
                case Kind.Mm1K:
                    result = new MMCKQueue(lambda, mu, 1, Inputs.PositiveInt(_capacity.Text, "Capacity", 100000)).Calculate();
                    break;
                case Kind.MmcK:
                    result = new MMCKQueue(lambda, mu, Servers(), Inputs.PositiveInt(_capacity.Text, "Capacity", 100000)).Calculate();
                    break;
                case Kind.ErlangB:
                    int lossServers = Servers();
                    result = new MMCKQueue(lambda, mu, lossServers, lossServers).Calculate();
                    break;
                case Kind.MmcN:
                    result = new MMCNQueue(lambda, mu, Servers(), Inputs.PositiveInt(_population.Text, "Population", 100000)).Calculate();
                    break;
                case Kind.Mg1:
                    result = new MG1Queue(lambda, mu, ServiceScv()).Calculate();
                    break;
                case Kind.Md1:
                    result = MG1Queue.Deterministic(lambda, mu).Calculate();
                    break;
                case Kind.Mek1:
                    result = MG1Queue.Erlang(lambda, mu, Inputs.PositiveInt(_phases.Text, "Erlang phases", 100000)).Calculate();
                    break;
                case Kind.Mgc:
                    result = new GGCQueue(lambda, mu, Servers(), 1.0, ServiceScv()).Calculate();
                    break;
                case Kind.Gm1:
                    result = ComputeGm1(lambda, mu);
                    break;
                case Kind.Gg1:
                    result = new GGCQueue(lambda, mu, 1, ArrivalScv(), ServiceScv()).Calculate();
                    break;
                case Kind.Ggc:
                    result = new GGCQueue(lambda, mu, Servers(), ArrivalScv(), ServiceScv()).Calculate();
                    break;
                default:
                    result = new MM1Queue(lambda, mu).Calculate();
                    break;
            }

            ShowLive(_results, () => Build(result));
        }
        catch (Exception error)
        {
            Show(_results, Widgets.ErrorBox(error.Message));
        }
    }

    /// <summary>Reads one priority class per line: arrival rate, service rate[, arrival SCV, service SCV].</summary>
    private List<PriorityClassSpec> ParseClasses()
    {
        List<PriorityClassSpec> specs = new List<PriorityClassSpec>();
        string[] lines = (_classes.Text ?? string.Empty).Split('\n');
        int lineNumber = 0;
        foreach (string rawLine in lines)
        {
            lineNumber++;
            string line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            string[] tokens = line.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length != 2 && tokens.Length != 4)
            {
                throw new ValueError("Class line " + lineNumber + ": enter 2 numbers (arrival rate, service rate) or 4 (plus the two SCVs).");
            }

            double[] values = new double[tokens.Length];
            for (int i = 0; i < tokens.Length; i++)
            {
                double parsed;
                if (!PyFloat.TryParse(tokens[i], out parsed))
                {
                    throw new ValueError("Class line " + lineNumber + ": \"" + tokens[i] + "\" is not a number.");
                }

                values[i] = parsed;
            }

            try
            {
                values[0] = TimeUnits.ToPerMinute(values[0]);
                values[1] = TimeUnits.ToPerMinute(values[1]);
                specs.Add(tokens.Length == 2
                    ? new PriorityClassSpec(values[0], values[1])
                    : new PriorityClassSpec(values[0], values[1], values[2], values[3]));
            }
            catch (ValueError error)
            {
                throw new ValueError("Class line " + lineNumber + ": " + error.Message);
            }
        }

        return specs;
    }

    private QueueModelResult ComputeGm1(double lambda, double mu)
    {
        int choice = _arrivalDistribution.SelectedIndex;
        if (choice == 1)
        {
            return new GM1Queue(lambda, mu, ArrivalPattern.Deterministic).Calculate();
        }

        if (choice == 2)
        {
            int phases = Inputs.PositiveInt(_phases.Text, "Erlang phases", 100000);
            return new GM1Queue(lambda, mu, ArrivalPattern.Erlang, phases).Calculate();
        }

        return new GM1Queue(lambda, mu, ArrivalPattern.Exponential).Calculate();
    }

    private int Servers()
    {
        return Inputs.PositiveInt(_servers.Text, "Servers", 100000);
    }

    private double ArrivalScv()
    {
        return Inputs.NonNegativeNumber(_arrivalScv.Text, "Arrival variability");
    }

    private double ServiceScv()
    {
        return Inputs.NonNegativeNumber(_serviceScv.Text, "Service variability");
    }

    private static string Plain(double value)
    {
        if (value == Math.Floor(value) && Math.Abs(value) < 1e9)
        {
            return value.ToString("F0", CultureInfo.InvariantCulture);
        }

        return Fmt.Num(value, 4);
    }

    private static Control Build(QueueModelResult result)
    {
        StackPanel root = new StackPanel { Spacing = 16 };
        Dictionary<string, double> m = result.Metrics;
        Dictionary<string, double> input = result.Input;

        List<Control> stats = new List<Control>();
        double value;

        if (input.TryGetValue("utilization", out value))
        {
            stats.Add(Widgets.Stat("Utilization ρ", Fmt.Pct(value), null, null, true));
        }
        else if (input.TryGetValue("offered_load", out value))
        {
            stats.Add(Widgets.Stat("Offered load a", Fmt.Num(value, 4), "busy servers", null, true));
        }

        stats.Add(Widgets.Stat("Wq", Fmt.Num(TimeUnits.Time(m["average_waiting_time"]), TimeUnits.Decimals(4)), TimeUnits.Short));
        stats.Add(Widgets.Stat("W", Fmt.Num(TimeUnits.Time(m["average_system_time"]), TimeUnits.Decimals(4)), TimeUnits.Short));
        stats.Add(Widgets.Stat("Lq", Fmt.Num(m["average_number_in_queue"], 4)));
        stats.Add(Widgets.Stat("L", Fmt.Num(m["average_number_in_system"], 4)));

        if (m.TryGetValue("probability_empty", out value))
        {
            stats.Add(Widgets.Stat("P(empty) P₀", Fmt.Num(value, 4)));
        }

        if (m.TryGetValue("probability_wait", out value))
        {
            stats.Add(Widgets.Stat("P(wait)", Fmt.Pct(value)));
        }

        if (m.TryGetValue("probability_blocking", out value))
        {
            stats.Add(Widgets.Stat("P(blocked)", Fmt.Pct(value)));
        }

        stats.Add(Widgets.Stat("Throughput", Fmt.Num(TimeUnits.Rate(m["throughput"]), 4), TimeUnits.PerShort));
        root.Children.Add(Widgets.Tiles(3, stats));

        if (result.Classes != null)
        {
            List<string[]> classRows = new List<string[]>();
            foreach (Dictionary<string, double> item in result.Classes)
            {
                classRows.Add(new[]
                {
                    Plain(item["priority"]),
                    Fmt.Num(TimeUnits.Rate(item["arrival_rate"]), 4),
                    Fmt.Num(TimeUnits.Rate(item["service_rate"]), 4),
                    Fmt.Pct(item["class_load"]),
                    Fmt.Pct(item["cumulative_load"]),
                    Fmt.Num(TimeUnits.Time(item["average_waiting_time"]), TimeUnits.Decimals(4)),
                    Fmt.Num(TimeUnits.Time(item["average_system_time"]), TimeUnits.Decimals(4)),
                    Fmt.Num(item["average_number_in_queue"], 4),
                    Fmt.Num(item["average_number_in_system"], 4),
                });
            }

            root.Children.Add(Widgets.Panel(
                "Results by priority class",
                null,
                Widgets.Table(
                    new[] { "Priority", "λ (" + TimeUnits.PerShort + ")", "μ (" + TimeUnits.PerShort + ")", "Class load", "Cumulative load", "Wq (" + TimeUnits.Short + ")", "W (" + TimeUnits.Short + ")", "Lq", "L" },
                    classRows,
                    60,
                    360)));
        }

        List<string[]> rows = new List<string[]>();
        foreach (KeyValuePair<string, object> pair in result.Assumptions)
        {
            string text = pair.Value is bool flag ? (flag ? "Yes" : "No") : Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            rows.Add(new[] { Fmt.Label(pair.Key), text });
        }

        root.Children.Add(Widgets.Panel(
            result.Model + " assumptions",
            null,
            Widgets.Table(new[] { "Assumption", "Value" }, rows, 50, 300)));

        List<string[]> inputRows = new List<string[]>();
        foreach (KeyValuePair<string, double> pair in result.Input)
        {
            if (pair.Key == "utilization")
            {
                continue;
            }

            string name = Fmt.Label(pair.Key) + (pair.Key.Contains("_rate") ? " (" + TimeUnits.PerShort + ")" : string.Empty);
            inputRows.Add(new[] { name, Plain(Math.Round(TimeUnits.Metric(pair.Key, pair.Value), 9)) });
        }

        root.Children.Add(Widgets.Panel(
            "Parameters used",
            null,
            Widgets.Table(new[] { "Parameter", "Value" }, inputRows, 50, 300)));

        return root;
    }
}

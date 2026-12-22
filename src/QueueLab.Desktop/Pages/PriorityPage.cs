using Avalonia.Controls;
using Avalonia.Layout;
using QueueLab.Core.DataProcessing;
using QueueLab.Core.Models;
using QueueLab.Core.Services;
using QueueLab.Core.Simulation;
using QueueLab.Desktop.Ui;

namespace QueueLab.Desktop.Pages;

/// <summary>The NADRA data served as two queues: priority and regular, compared with FCFS.</summary>
internal sealed class PriorityPage : PageBase
{
    private readonly ComboBox _rule;
    private readonly TextBox _share;
    private readonly TextBox _servers;
    private readonly ActionButton _run;
    private readonly ContentControl _results = new ContentControl();

    public PriorityPage()
    {
        Body.Children.Add(Widgets.PageHeader(
            "NADRA simulation",
            "Priority Queue",
            "Non-preemptive: a free server calls the priority queue first. Who has priority is an assumption, not recorded data."));

        _rule = Widgets.Combo(new[] { "Senior citizens (assumed)", "Female customers" });
        _share = Widgets.Input("10");
        _servers = Widgets.Input("3");
        StackPanel shareField = Widgets.Field("Senior citizens (%)", _share, "Spread evenly by arrival order.");
        _rule.SelectionChanged += (sender, e) => shareField.IsVisible = _rule.SelectedIndex == 0;

        _run = new ActionButton("Run priority queue");
        _run.HorizontalAlignment = HorizontalAlignment.Stretch;
        _run.Clicked += (sender, e) => Run();

        Control form = Widgets.Panel(
            "Configuration",
            null,
            FormStack(Widgets.Field("Who gets priority", _rule), shareField, Widgets.Field("Number of servers", _servers), _run));

        Body.Children.Add(TwoColumns(form, _results));
        Run();
    }

    private async void Run()
    {
        _run.Enabled = false;
        try
        {
            int servers = Inputs.PositiveInt(_servers.Text, "Servers", Inputs.MaxServers);
            bool female = _rule.SelectedIndex == 1;
            double share = female ? 0 : Inputs.PositiveNumber(_share.Text, "Senior citizen share");
            if (share > 100)
            {
                throw new QueueLab.Core.Common.ValueError("Senior citizen share must not exceed 100.");
            }

            HashSet<string> priority = new HashSet<string>();
            (SimulationResult Fcfs, SimulationResult Priority) run = await Task.Run(() =>
            {
                List<Customer> customers = NadraDataLoader.LoadFile(Inputs.NadraFile);
                List<Customer> ordered = customers.OrderBy(c => c.ArrivalMin ?? 0.0).ToList();
                for (int i = 0; i < ordered.Count; i++)
                {
                    bool chosen = female
                        ? ordered[i].Gender == "F"
                        : Math.Floor((i + 1) * share / 100.0) > Math.Floor(i * share / 100.0);
                    if (chosen)
                    {
                        priority.Add(ordered[i].CustomerId);
                    }
                }

                return (SimulationService.RunMultiServer(customers, servers), PrioritySimulation.Run(customers, servers, priority));
            });

            ShowLive(_results, () => Build(run.Fcfs, run.Priority, priority));
        }
        catch (Exception error)
        {
            Show(_results, Widgets.ErrorBox(error.Message));
        }
        finally
        {
            _run.Enabled = true;
        }
    }

    private static Control Build(SimulationResult fcfs, SimulationResult prioritised, HashSet<string> priority)
    {
        List<string[]> summary = new List<string[]>();
        foreach ((string name, bool? wanted) in new (string, bool?)[] { ("Priority", true), ("Regular", false), ("All", null) })
        {
            Func<CustomerSimulationResult, bool> inClass = c => wanted == null || priority.Contains(c.CustomerId) == wanted;
            List<double> before = fcfs.CustomerResults.Where(inClass).Select(c => c.WaitingTime).ToList();
            List<double> after = prioritised.CustomerResults.Where(inClass).Select(c => c.WaitingTime).ToList();
            summary.Add(new[] { name, after.Count.ToString(), Average(before), Average(after) });
        }

        StackPanel root = new StackPanel { Spacing = 16 };
        root.Children.Add(Widgets.Panel(
            "Priority vs FCFS",
            "Average waiting time (" + TimeUnits.Long + ")",
            Widgets.Table(new[] { "Class", "Customers", "Wait, FCFS", "Wait, priority" }, summary, 10, 200)));
        root.Children.Add(QueuePanel("Priority queue", prioritised, c => priority.Contains(c.CustomerId)));
        root.Children.Add(QueuePanel("Regular queue", prioritised, c => !priority.Contains(c.CustomerId)));
        return root;
    }

    private static string Average(List<double> waits)
    {
        return Fmt.Num(waits.Count == 0 ? null : TimeUnits.Time(waits.Average()), TimeUnits.Decimals(2));
    }

    private static Control QueuePanel(string title, SimulationResult result, Func<CustomerSimulationResult, bool> member)
    {
        List<string[]> rows = result.CustomerResults.Where(member).OrderBy(c => c.ServiceStart).Select(c => new[]
        {
            c.CustomerId,
            Fmt.Num(TimeUnits.Time(c.ArrivalTime), TimeUnits.Decimals(2)),
            Fmt.Num(TimeUnits.Time(c.ServiceStart), TimeUnits.Decimals(2)),
            Fmt.Num(TimeUnits.Time(c.WaitingTime), TimeUnits.Decimals(2)),
            c.ServerId.ToString(),
        }).ToList();

        return Widgets.Panel(
            title,
            rows.Count + " customers in service order · times in " + TimeUnits.Long,
            Widgets.Table(new[] { "ID", "Arrival", "Service start", "Wait", "Server" }, rows, 500, 320));
    }
}

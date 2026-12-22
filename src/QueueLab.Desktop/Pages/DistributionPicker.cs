using Avalonia.Controls;
using QueueLab.Core.Simulation;
using QueueLab.Desktop.Ui;

namespace QueueLab.Desktop.Pages;

/// <summary>
/// A distribution drop-down plus the one parameter box that some distributions need (Erlang shape or SCV).
/// Used wherever the user chooses an arrival or service-time distribution for a simulation.
/// </summary>
internal sealed class DistributionPicker
{
    private static readonly string[] Names =
    {
        "Exponential",
        "Deterministic",
        "Uniform",
        "Erlang-k",
        "Gamma",
        "Lognormal",
        "Hyperexponential",
    };

    private readonly ComboBox _choice;
    private readonly TextBox _parameter;
    private readonly TextBlock _parameterLabel;
    private readonly StackPanel _parameterField;

    public DistributionPicker(string label)
    {
        _choice = Widgets.Combo(Names);
        _parameter = Widgets.Input("2");

        StackPanel choiceField = Widgets.Field(label, _choice);
        _parameterField = Widgets.Field("Shape k", _parameter, null);
        _parameterLabel = (TextBlock)_parameterField.Children[0];
        _parameterField.IsVisible = false;

        Field = new StackPanel { Spacing = 10 };
        Field.Children.Add(choiceField);
        Field.Children.Add(_parameterField);

        _choice.SelectionChanged += (sender, e) => OnChoiceChanged();
    }

    /// <summary>The control to place in a form.</summary>
    public StackPanel Field { get; }

    private void OnChoiceChanged()
    {
        switch (_choice.SelectedIndex)
        {
            case 3:
                _parameterLabel.Text = "Erlang shape k (whole number)";
                _parameter.Text = "2";
                _parameterField.IsVisible = true;
                break;
            case 4:
                _parameterLabel.Text = "Gamma SCV (cv², above 0)";
                _parameter.Text = "0.5";
                _parameterField.IsVisible = true;
                break;
            case 5:
                _parameterLabel.Text = "Lognormal SCV (cv², above 0)";
                _parameter.Text = "1";
                _parameterField.IsVisible = true;
                break;
            case 6:
                _parameterLabel.Text = "Hyperexponential SCV (at least 1)";
                _parameter.Text = "2";
                _parameterField.IsVisible = true;
                break;
            default:
                _parameterField.IsVisible = false;
                break;
        }
    }

    /// <summary>Reads the current choice. Throws a <see cref="QueueLab.Core.Common.ValueError"/> for a bad parameter.</summary>
    public TimeDistribution Build()
    {
        switch (_choice.SelectedIndex)
        {
            case 1:
                return TimeDistribution.DeterministicDistribution;
            case 2:
                return TimeDistribution.UniformDistribution;
            case 3:
                return TimeDistribution.Erlang(Inputs.PositiveInt(_parameter.Text, "Erlang shape", TimeDistribution.MaxErlangShape));
            case 4:
                return TimeDistribution.Gamma(Inputs.PositiveNumber(_parameter.Text, "Gamma SCV"));
            case 5:
                return TimeDistribution.LogNormal(Inputs.PositiveNumber(_parameter.Text, "Lognormal SCV"));
            case 6:
                return TimeDistribution.HyperExponential(Inputs.PositiveNumber(_parameter.Text, "Hyperexponential SCV"));
            default:
                return TimeDistribution.ExponentialDistribution;
        }
    }
}

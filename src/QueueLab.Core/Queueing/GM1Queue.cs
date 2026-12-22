using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

/// <summary>How inter-arrival times are distributed in a <see cref="GM1Queue"/>.</summary>
public enum ArrivalPattern
{
    Exponential,
    Deterministic,
    Erlang,
}

/// <summary>
/// Exact G/M/1 queue: renewal arrivals (exponential, deterministic or Erlang-k inter-arrival times), one exponential
/// server. The probability that an arrival finds the server busy is σ, the root in (0, 1) of σ = A*(μ(1 - σ)) where
/// A* is the Laplace transform of the inter-arrival time. Then Wq = σ / (μ(1 - σ)) and W = 1 / (μ(1 - σ)).
/// </summary>
public sealed class GM1Queue
{
    private readonly double _arrivalRate;
    private readonly double _serviceRate;
    private readonly ArrivalPattern _pattern;
    private readonly int _phases;

    public GM1Queue(double arrivalRate, double serviceRate, ArrivalPattern pattern, int erlangPhases = 2)
    {
        _arrivalRate = arrivalRate;
        _serviceRate = serviceRate;
        _pattern = pattern;
        _phases = pattern == ArrivalPattern.Erlang ? erlangPhases : 1;

        QueueMath.RequirePositive(arrivalRate, "Arrival rate");
        QueueMath.RequirePositive(serviceRate, "Service rate");
        if (pattern == ArrivalPattern.Erlang)
        {
            QueueMath.RequireCount(erlangPhases, "Erlang phases");
        }

        if (arrivalRate >= serviceRate)
        {
            throw new ValueError("G/M/1 is unstable: arrival rate must be less than service rate.");
        }
    }

    public string ModelName
    {
        get
        {
            switch (_pattern)
            {
                case ArrivalPattern.Deterministic:
                    return "D/M/1";
                case ArrivalPattern.Erlang:
                    return "E" + _phases + "/M/1";
                default:
                    return "M/M/1";
            }
        }
    }

    /// <summary>
    /// g(ε) = ε + A*(με) - 1, written with ε = 1 - σ so that it stays accurate when ρ is close to 1.
    /// g is negative just above 0 (when ρ &lt; 1) and positive at ε = 1; its root is 1 - σ.
    /// </summary>
    private double Residual(double epsilon)
    {
        double x = epsilon / (_arrivalRate / _serviceRate); // μ·ε / λ
        double lstMinusOne;
        switch (_pattern)
        {
            case ArrivalPattern.Deterministic:
                lstMinusOne = ExpMinusOne(-x);
                break;
            case ArrivalPattern.Erlang:
                // (1 + x/k)^(-k) - 1
                lstMinusOne = ExpMinusOne(-_phases * Log1P(x / _phases));
                break;
            default:
                lstMinusOne = -x / (1.0 + x);
                break;
        }

        return epsilon + lstMinusOne;
    }

    // Math.ExpM1 / Math.Log1P do not exist in .NET 8, so small accurate versions are used.
    private static double ExpMinusOne(double x)
    {
        if (Math.Abs(x) < 1e-5)
        {
            return x + x * x / 2.0 + x * x * x / 6.0;
        }

        return Math.Exp(x) - 1.0;
    }

    private static double Log1P(double x)
    {
        if (Math.Abs(x) < 1e-5)
        {
            return x - x * x / 2.0 + x * x * x / 3.0;
        }

        return Math.Log(1.0 + x);
    }

    private double SolveEpsilon()
    {
        double lo = 0.0;
        double hi = 1.0;
        for (int i = 0; i < 200; i++)
        {
            double mid = (lo + hi) / 2.0;
            if (Residual(mid) < 0)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        return (lo + hi) / 2.0;
    }

    public QueueModelResult Calculate()
    {
        double lam = _arrivalRate;
        double mu = _serviceRate;
        double rho = lam / mu;

        double epsilon = SolveEpsilon();
        double sigma = 1.0 - epsilon;

        double averageWaitingTime = sigma / (mu * epsilon);
        double averageSystemTime = 1.0 / (mu * epsilon);
        double averageNumberInQueue = lam * averageWaitingTime;
        double averageNumberInSystem = lam * averageSystemTime;

        QueueModelResult result = new QueueModelResult { Model = ModelName };
        string arrivals = _pattern == ArrivalPattern.Deterministic
            ? "Deterministic"
            : (_pattern == ArrivalPattern.Erlang ? "Erlang-" + _phases : "Poisson");
        QueueMath.SetBasicAssumptions(result, arrivals, "Exponential", 1, "Unlimited", "Exact (root of the G/M/1 equation)");

        result.Input["arrival_rate"] = lam;
        result.Input["service_rate"] = mu;
        if (_pattern == ArrivalPattern.Erlang)
        {
            result.Input["erlang_phases"] = _phases;
        }

        result.Input["utilization"] = PyMath.Round(rho, 6);

        result.Metrics["probability_empty"] = PyMath.Round(1 - rho, 6);
        result.Metrics["probability_wait"] = PyMath.Round(sigma, 6);
        result.Metrics["average_number_in_queue"] = PyMath.Round(averageNumberInQueue, 6);
        result.Metrics["average_number_in_system"] = PyMath.Round(averageNumberInSystem, 6);
        result.Metrics["average_waiting_time"] = PyMath.Round(averageWaitingTime, 6);
        result.Metrics["average_system_time"] = PyMath.Round(averageSystemTime, 6);
        result.Metrics["throughput"] = lam;

        return result;
    }
}

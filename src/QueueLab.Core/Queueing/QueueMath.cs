using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

/// <summary>Validation and numeric helpers shared by the analytical queueing models.</summary>
internal static class QueueMath
{
    /// <summary>Largest server count / capacity / population accepted by the models (keeps arrays small).</summary>
    public const int MaxStates = 100_000;

    public static void RequirePositive(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ValueError(name + " must be a finite number.");
        }

        if (value <= 0)
        {
            throw new ValueError(name + " must be greater than zero.");
        }
    }

    /// <summary>A squared coefficient of variation: finite and zero or greater (0 = deterministic, 1 = exponential).</summary>
    public static void RequireScv(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ValueError(name + " must be a finite number.");
        }

        if (value < 0)
        {
            throw new ValueError(name + " must be zero or greater.");
        }
    }

    public static void RequireCount(int value, string name, int minimum = 1)
    {
        if (value < minimum)
        {
            throw new ValueError(name + " must be at least " + minimum + ".");
        }

        if (value > MaxStates)
        {
            throw new ValueError(name + " must not exceed " + MaxStates.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + ".");
        }
    }

    /// <summary>
    /// Erlang B (blocking probability of an M/M/c/c loss system) for offered load <paramref name="a"/>,
    /// using the numerically stable recursion B(n) = a·B(n-1) / (n + a·B(n-1)).
    /// </summary>
    public static double ErlangB(double a, int c)
    {
        double b = 1.0;
        for (int n = 1; n <= c; n++)
        {
            b = a * b / (n + a * b);
        }

        return b;
    }

    /// <summary>Erlang C (probability that an arrival must wait in an M/M/c queue). Requires a &lt; c.</summary>
    public static double ErlangC(double a, int c)
    {
        double b = ErlangB(a, c);
        double rho = a / c;
        return b / (1 - rho * (1 - b));
    }

    /// <summary>Turns log-weights into probabilities that sum to 1 (subtracts the maximum first, so nothing overflows).</summary>
    public static double[] NormalizeLogWeights(double[] logWeights)
    {
        double max = double.NegativeInfinity;
        foreach (double w in logWeights)
        {
            if (w > max)
            {
                max = w;
            }
        }

        double[] p = new double[logWeights.Length];
        for (int i = 0; i < p.Length; i++)
        {
            p[i] = Math.Exp(logWeights[i] - max);
        }

        double total = PyMath.Sum(p);
        for (int i = 0; i < p.Length; i++)
        {
            p[i] /= total;
        }

        return p;
    }

    public static void SetBasicAssumptions(
        QueueModelResult result,
        string arrivals,
        string service,
        object servers,
        string capacity,
        string method)
    {
        result.Assumptions["arrival_distribution"] = arrivals;
        result.Assumptions["service_distribution"] = service;
        result.Assumptions["server_count"] = servers;
        result.Assumptions["queue_capacity"] = capacity;
        result.Assumptions["queue_discipline"] = "FCFS";
        result.Assumptions["steady_state"] = true;
        result.Assumptions["solution_method"] = method;
    }
}

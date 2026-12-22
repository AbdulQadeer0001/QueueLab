using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

public enum PriorityDiscipline
{
    /// <summary>A customer in service is never interrupted; the next customer is the highest-priority one waiting.</summary>
    NonPreemptive,

    /// <summary>A higher-priority arrival interrupts a lower-priority customer, who later resumes where it stopped.</summary>
    PreemptiveResume,
}

/// <summary>One priority class: its arrival stream and service times (class 1 in the list has the highest priority).</summary>
public sealed class PriorityClassSpec
{
    public PriorityClassSpec(double arrivalRate, double serviceRate, double arrivalScv = 1.0, double serviceScv = 1.0)
    {
        QueueMath.RequirePositive(arrivalRate, "Arrival rate");
        QueueMath.RequirePositive(serviceRate, "Service rate");
        QueueMath.RequireScv(arrivalScv, "Arrival SCV");
        QueueMath.RequireScv(serviceScv, "Service SCV");

        ArrivalRate = arrivalRate;
        ServiceRate = serviceRate;
        ArrivalScv = arrivalScv;
        ServiceScv = serviceScv;
    }

    public double ArrivalRate { get; }

    public double ServiceRate { get; }

    /// <summary>Squared coefficient of variation of the inter-arrival times (1 = Poisson).</summary>
    public double ArrivalScv { get; }

    /// <summary>Squared coefficient of variation of the service times (1 = exponential).</summary>
    public double ServiceScv { get; }
}

/// <summary>
/// Priority queue with one or c servers and K priority classes (FCFS inside a class), non-preemptive or
/// preemptive-resume.
/// <list type="bullet">
/// <item>Exact: single server with Poisson arrivals (M/M/1 and M/G/1 priority: Cobham and preemptive-resume formulas,
/// each class may have its own service rate / SCV); c servers with Poisson arrivals, exponential service and one
/// common service rate (M/M/c priority).</item>
/// <item>Approximation (everything else, i.e. G/G/1 and G/G/c): the aggregate of the relevant classes is solved with
/// the Allen–Cunneen G/G/c formula and split between the classes with the same priority structure.</item>
/// </list>
/// </summary>
public sealed class PriorityQueueModel
{
    public const int MaxClasses = 50;

    private readonly int _serverCount;
    private readonly PriorityDiscipline _discipline;
    private readonly List<PriorityClassSpec> _classes;

    public PriorityQueueModel(int serverCount, PriorityDiscipline discipline, IReadOnlyList<PriorityClassSpec> classes)
    {
        QueueMath.RequireCount(serverCount, "Server count");
        if (classes == null || classes.Count < 1)
        {
            throw new ValueError("Provide at least one priority class.");
        }

        if (classes.Count > MaxClasses)
        {
            throw new ValueError("Priority classes must not exceed " + MaxClasses + ".");
        }

        _serverCount = serverCount;
        _discipline = discipline;
        _classes = new List<PriorityClassSpec>(classes);

        double load = 0.0;
        foreach (PriorityClassSpec spec in _classes)
        {
            load += spec.ArrivalRate / (serverCount * spec.ServiceRate);
        }

        if (load >= 1.0)
        {
            throw new ValueError("The queue is unstable: the total load across all priority classes must be less than the total service capacity.");
        }
    }

    private bool AllPoissonArrivals
    {
        get { return _classes.TrueForAll(x => x.ArrivalScv == 1.0); }
    }

    private bool AllExponentialService
    {
        get { return _classes.TrueForAll(x => x.ServiceScv == 1.0); }
    }

    private bool EqualServiceRates
    {
        get { return _classes.TrueForAll(x => x.ServiceRate == _classes[0].ServiceRate); }
    }

    public string ModelName
    {
        get
        {
            bool markov = AllPoissonArrivals && AllExponentialService;
            string name;
            if (_serverCount == 1)
            {
                name = markov ? "M/M/1" : (AllPoissonArrivals ? "M/G/1" : "G/G/1");
            }
            else
            {
                name = markov ? "M/M/c" : (AllPoissonArrivals ? "M/G/c" : "G/G/c");
            }

            return name + " priority";
        }
    }

    private bool IsExact
    {
        get
        {
            if (_serverCount == 1)
            {
                return AllPoissonArrivals;
            }

            return AllPoissonArrivals && AllExponentialService && EqualServiceRates;
        }
    }

    /// <summary>
    /// Allen–Cunneen mean queue length and offered load of the aggregate of classes 1..upTo
    /// (arrivals superposed, service times mixed).
    /// </summary>
    private void Aggregate(int upTo, out double averageQueue, out double offeredLoad)
    {
        double totalRate = 0.0;
        for (int i = 0; i < upTo; i++)
        {
            totalRate += _classes[i].ArrivalRate;
        }

        double meanService = 0.0;
        double secondMoment = 0.0;
        double arrivalScv = 0.0;
        for (int i = 0; i < upTo; i++)
        {
            PriorityClassSpec spec = _classes[i];
            double share = spec.ArrivalRate / totalRate;
            double mean = 1.0 / spec.ServiceRate;
            meanService += share * mean;
            secondMoment += share * (1.0 + spec.ServiceScv) * mean * mean;
            arrivalScv += share * spec.ArrivalScv;
        }

        double serviceScv = Math.Max(secondMoment / (meanService * meanService) - 1.0, 0.0);
        offeredLoad = totalRate * meanService;
        double rho = offeredLoad / _serverCount;
        double probabilityWait = QueueMath.ErlangC(offeredLoad, _serverCount);
        averageQueue = probabilityWait * rho / (1.0 - rho) * (arrivalScv + serviceScv) / 2.0;
    }

    public QueueModelResult Calculate()
    {
        int n = _classes.Count;
        int c = _serverCount;

        // sigma[k] = share of the total server capacity used by classes 1..k
        double[] sigma = new double[n + 1];
        double totalRate = 0.0;
        for (int k = 1; k <= n; k++)
        {
            sigma[k] = sigma[k - 1] + _classes[k - 1].ArrivalRate / (c * _classes[k - 1].ServiceRate);
            totalRate += _classes[k - 1].ArrivalRate;
        }

        double[] waiting = new double[n];
        double[] system = new double[n];

        if (_discipline == PriorityDiscipline.NonPreemptive)
        {
            double queue;
            double load;
            Aggregate(n, out queue, out load);
            double aggregateWait = queue / totalRate;

            for (int k = 1; k <= n; k++)
            {
                waiting[k - 1] = aggregateWait * (1.0 - sigma[n]) / ((1.0 - sigma[k - 1]) * (1.0 - sigma[k]));
                system[k - 1] = waiting[k - 1] + 1.0 / _classes[k - 1].ServiceRate;
            }
        }
        else if (c == 1 && AllPoissonArrivals)
        {
            // Exact M/G/1 preemptive-resume: T_k = E[S_k]/(1 - s_(k-1)) + R_k / ((1 - s_(k-1))(1 - s_k))
            double residual = 0.0;
            for (int k = 1; k <= n; k++)
            {
                PriorityClassSpec spec = _classes[k - 1];
                double mean = 1.0 / spec.ServiceRate;
                residual += spec.ArrivalRate * (1.0 + spec.ServiceScv) * mean * mean / 2.0;
                system[k - 1] = mean / (1.0 - sigma[k - 1]) + residual / ((1.0 - sigma[k - 1]) * (1.0 - sigma[k]));
                waiting[k - 1] = system[k - 1] - mean;
            }
        }
        else
        {
            // Classes 1..k do not feel lower classes, so N(1..k) is the aggregate system's number in system;
            // class k holds the difference (Little's law then gives its time).
            double previous = 0.0;
            for (int k = 1; k <= n; k++)
            {
                double queue;
                double load;
                Aggregate(k, out queue, out load);
                double inSystem = queue + load;
                PriorityClassSpec spec = _classes[k - 1];
                system[k - 1] = (inSystem - previous) / spec.ArrivalRate;
                waiting[k - 1] = system[k - 1] - 1.0 / spec.ServiceRate;
                previous = inSystem;
            }
        }

        List<Dictionary<string, double>> classRows = new List<Dictionary<string, double>>();
        double weightedWait = 0.0;
        double weightedSystem = 0.0;
        for (int k = 1; k <= n; k++)
        {
            PriorityClassSpec spec = _classes[k - 1];
            double wq = Math.Max(waiting[k - 1], 0.0);
            double w = system[k - 1];

            Dictionary<string, double> row = new Dictionary<string, double>();
            row["priority"] = k;
            row["arrival_rate"] = spec.ArrivalRate;
            row["service_rate"] = spec.ServiceRate;
            row["class_load"] = PyMath.Round(spec.ArrivalRate / (c * spec.ServiceRate), 6);
            row["cumulative_load"] = PyMath.Round(sigma[k], 6);
            row["average_waiting_time"] = PyMath.Round(wq, 6);
            row["average_system_time"] = PyMath.Round(w, 6);
            row["average_number_in_queue"] = PyMath.Round(spec.ArrivalRate * wq, 6);
            row["average_number_in_system"] = PyMath.Round(spec.ArrivalRate * w, 6);
            classRows.Add(row);

            weightedWait += spec.ArrivalRate * wq;
            weightedSystem += spec.ArrivalRate * w;
        }

        QueueModelResult result = new QueueModelResult { Model = ModelName, Classes = classRows };
        QueueMath.SetBasicAssumptions(
            result,
            AllPoissonArrivals ? "Poisson" : "General",
            AllExponentialService ? "Exponential" : "General",
            c,
            "Unlimited",
            IsExact ? "Exact" : "Approximation (Allen-Cunneen on the aggregate of the classes)");
        result.Assumptions["queue_discipline"] = _discipline == PriorityDiscipline.NonPreemptive
            ? "Priority, non-preemptive (FCFS within a class)"
            : "Priority, preemptive-resume (FCFS within a class)";
        result.Assumptions["priority_classes"] = n;

        result.Input["server_count"] = c;
        result.Input["class_count"] = n;
        result.Input["total_arrival_rate"] = PyMath.Round(totalRate, 6);
        result.Input["utilization"] = PyMath.Round(sigma[n], 6);

        result.Metrics["average_number_in_queue"] = PyMath.Round(weightedWait, 6);
        result.Metrics["average_number_in_system"] = PyMath.Round(weightedSystem, 6);
        result.Metrics["average_waiting_time"] = PyMath.Round(weightedWait / totalRate, 6);
        result.Metrics["average_system_time"] = PyMath.Round(weightedSystem / totalRate, 6);
        result.Metrics["throughput"] = PyMath.Round(totalRate, 6);

        return result;
    }
}

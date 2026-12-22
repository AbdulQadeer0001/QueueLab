using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

/// <summary>
/// Analytical M/M/c//N queue (finite-source or "machine repair" model): N sources, each of which generates a new
/// request after an exponential time with rate λ once it is idle; c exponential servers with rate μ each. A request
/// that is waiting or in service blocks its source, so the arrival rate is (N - n)·λ when n requests are in the system.
/// </summary>
public sealed class MMCNQueue
{
    private readonly double _arrivalRate;
    private readonly double _serviceRate;
    private readonly int _serverCount;
    private readonly int _population;

    public MMCNQueue(double arrivalRatePerSource, double serviceRate, int serverCount, int population)
    {
        _arrivalRate = arrivalRatePerSource;
        _serviceRate = serviceRate;
        _serverCount = serverCount;
        _population = population;

        QueueMath.RequirePositive(arrivalRatePerSource, "Arrival rate per source");
        QueueMath.RequirePositive(serviceRate, "Service rate");
        QueueMath.RequireCount(serverCount, "Server count");
        QueueMath.RequireCount(population, "Population");
    }

    public string ModelName
    {
        get { return _serverCount == 1 ? "M/M/1//N" : "M/M/c//N"; }
    }

    public QueueModelResult Calculate()
    {
        double lam = _arrivalRate;
        double mu = _serviceRate;
        int c = _serverCount;
        int total = _population;
        double a = lam / mu;

        // p_n = p_(n-1) · (N - n + 1)·a / min(n, c)
        double[] logWeights = new double[total + 1];
        logWeights[0] = 0.0;
        for (int n = 1; n <= total; n++)
        {
            logWeights[n] = logWeights[n - 1] + Math.Log((total - n + 1) * a) - Math.Log(Math.Min(n, c));
        }

        double[] p = QueueMath.NormalizeLogWeights(logWeights);

        double numberInSystem = 0.0;
        double numberInQueue = 0.0;
        double idleSources = 0.0; // E[N - n]
        double arrivalsThatWait = 0.0; // sum over n >= c of (N - n)·p_n
        for (int n = 0; n <= total; n++)
        {
            numberInSystem += n * p[n];
            idleSources += (total - n) * p[n];
            if (n > c)
            {
                numberInQueue += (n - c) * p[n];
            }

            if (n >= c)
            {
                arrivalsThatWait += (total - n) * p[n];
            }
        }

        double effectiveArrivalRate = lam * idleSources;
        double averageSystemTime = numberInSystem / effectiveArrivalRate;
        double averageWaitingTime = numberInQueue / effectiveArrivalRate;
        double utilization = effectiveArrivalRate / (c * mu);
        double probabilityWait = arrivalsThatWait / idleSources;

        QueueModelResult result = new QueueModelResult { Model = ModelName };
        QueueMath.SetBasicAssumptions(
            result,
            "Finite source (exponential think time)",
            "Exponential",
            c,
            "Not applicable (population " + total + ")",
            "Exact");

        result.Input["arrival_rate_per_source"] = lam;
        result.Input["service_rate_per_server"] = mu;
        result.Input["server_count"] = c;
        result.Input["population"] = total;
        result.Input["utilization"] = PyMath.Round(utilization, 6);

        result.Metrics["probability_empty"] = PyMath.Round(p[0], 6);
        result.Metrics["probability_wait"] = PyMath.Round(probabilityWait, 6);
        result.Metrics["average_number_in_queue"] = PyMath.Round(numberInQueue, 6);
        result.Metrics["average_number_in_system"] = PyMath.Round(numberInSystem, 6);
        result.Metrics["average_waiting_time"] = PyMath.Round(averageWaitingTime, 6);
        result.Metrics["average_system_time"] = PyMath.Round(averageSystemTime, 6);
        result.Metrics["effective_arrival_rate"] = PyMath.Round(effectiveArrivalRate, 6);
        result.Metrics["throughput"] = PyMath.Round(effectiveArrivalRate, 6);

        return result;
    }
}

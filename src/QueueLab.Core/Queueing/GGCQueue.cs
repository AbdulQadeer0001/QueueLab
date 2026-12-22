using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

/// <summary>
/// Approximate G/G/c queue (Allen–Cunneen): arrivals and service times are described only by their means and
/// squared coefficients of variation (ca², cs²). With c = 1 this is Kingman's G/G/1 formula; with ca² = 1 it is the
/// usual M/G/c approximation. It is exact for M/M/c (ca² = cs² = 1) and for M/G/1 (ca² = 1, c = 1).
/// </summary>
public sealed class GGCQueue
{
    private readonly double _arrivalRate;
    private readonly double _serviceRate;
    private readonly int _serverCount;
    private readonly double _arrivalScv;
    private readonly double _serviceScv;

    public GGCQueue(double arrivalRate, double serviceRate, int serverCount, double arrivalScv, double serviceScv)
    {
        _arrivalRate = arrivalRate;
        _serviceRate = serviceRate;
        _serverCount = serverCount;
        _arrivalScv = arrivalScv;
        _serviceScv = serviceScv;

        QueueMath.RequirePositive(arrivalRate, "Arrival rate");
        QueueMath.RequirePositive(serviceRate, "Service rate");
        QueueMath.RequireCount(serverCount, "Server count");
        QueueMath.RequireScv(arrivalScv, "Arrival SCV");
        QueueMath.RequireScv(serviceScv, "Service SCV");

        if (arrivalRate >= serverCount * serviceRate)
        {
            throw new ValueError("The queue is unstable: arrival rate must be less than the total service capacity.");
        }
    }

    /// <summary>"G/G/1", "G/G/c", "M/G/c" (when ca² = 1) or "M/G/1".</summary>
    public string ModelName
    {
        get
        {
            bool poisson = _arrivalScv == 1.0;
            if (_serverCount == 1)
            {
                return poisson ? "M/G/1" : "G/G/1";
            }

            return poisson ? "M/G/c" : "G/G/c";
        }
    }

    public QueueModelResult Calculate()
    {
        double lam = _arrivalRate;
        double mu = _serviceRate;
        int c = _serverCount;

        double a = lam / mu;
        double rho = a / c;
        double probabilityWait = QueueMath.ErlangC(a, c);

        double variability = (_arrivalScv + _serviceScv) / 2.0;
        double averageNumberInQueue = probabilityWait * rho / (1 - rho) * variability;
        double averageWaitingTime = averageNumberInQueue / lam;
        double averageSystemTime = averageWaitingTime + 1 / mu;
        double averageNumberInSystem = averageNumberInQueue + a;

        QueueModelResult result = new QueueModelResult { Model = ModelName };
        QueueMath.SetBasicAssumptions(
            result,
            _arrivalScv == 1.0 ? "Poisson" : "General",
            "General",
            c,
            "Unlimited",
            c == 1 && _arrivalScv == 1.0 ? "Exact (Pollaczek-Khinchine)" : "Approximation (Allen-Cunneen)");

        result.Input["arrival_rate"] = lam;
        result.Input["service_rate_per_server"] = mu;
        result.Input["server_count"] = c;
        result.Input["arrival_scv"] = _arrivalScv;
        result.Input["service_scv"] = _serviceScv;
        result.Input["utilization"] = PyMath.Round(rho, 6);

        if (c == 1)
        {
            // For a single server the idle probability is exactly 1 - ρ whatever the distributions are.
            result.Metrics["probability_empty"] = PyMath.Round(1 - rho, 6);
        }

        result.Metrics["probability_wait"] = PyMath.Round(probabilityWait, 6);
        result.Metrics["average_number_in_queue"] = PyMath.Round(averageNumberInQueue, 6);
        result.Metrics["average_number_in_system"] = PyMath.Round(averageNumberInSystem, 6);
        result.Metrics["average_waiting_time"] = PyMath.Round(averageWaitingTime, 6);
        result.Metrics["average_system_time"] = PyMath.Round(averageSystemTime, 6);
        result.Metrics["throughput"] = lam;

        return result;
    }
}

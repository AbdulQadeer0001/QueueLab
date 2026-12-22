using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

/// <summary>
/// Analytical M/G/1 queue (exact, Pollaczek–Khinchine): Poisson arrivals, one server with a general service-time
/// distribution described by its mean (1/μ) and squared coefficient of variation cs².
/// cs² = 1 gives M/M/1, cs² = 0 gives M/D/1 and cs² = 1/k gives M/E_k/1.
/// </summary>
public sealed class MG1Queue
{
    private readonly double _arrivalRate;
    private readonly double _serviceRate;
    private readonly double _serviceScv;
    private readonly string _model;
    private readonly string _serviceLabel;

    public MG1Queue(double arrivalRate, double serviceRate, double serviceScv)
        : this(arrivalRate, serviceRate, serviceScv, "M/G/1", "General")
    {
    }

    private MG1Queue(double arrivalRate, double serviceRate, double serviceScv, string model, string serviceLabel)
    {
        _arrivalRate = arrivalRate;
        _serviceRate = serviceRate;
        _serviceScv = serviceScv;
        _model = model;
        _serviceLabel = serviceLabel;

        QueueMath.RequirePositive(arrivalRate, "Arrival rate");
        QueueMath.RequirePositive(serviceRate, "Service rate");
        QueueMath.RequireScv(serviceScv, "Service SCV");

        if (arrivalRate >= serviceRate)
        {
            throw new ValueError(model + " is unstable: arrival rate must be less than service rate.");
        }
    }

    /// <summary>M/D/1: deterministic service times.</summary>
    public static MG1Queue Deterministic(double arrivalRate, double serviceRate)
    {
        return new MG1Queue(arrivalRate, serviceRate, 0.0, "M/D/1", "Deterministic");
    }

    /// <summary>M/E_k/1: Erlang-k service times (k exponential phases), cs² = 1/k.</summary>
    public static MG1Queue Erlang(double arrivalRate, double serviceRate, int phases)
    {
        QueueMath.RequireCount(phases, "Erlang phases");
        return new MG1Queue(arrivalRate, serviceRate, 1.0 / phases, "M/E" + phases + "/1", "Erlang-" + phases);
    }

    public QueueModelResult Calculate()
    {
        double lam = _arrivalRate;
        double mu = _serviceRate;
        double rho = lam / mu;

        // Lq = ρ² (1 + cs²) / (2 (1 - ρ));  Little's law gives the rest.
        double averageNumberInQueue = rho * rho * (1 + _serviceScv) / (2 * (1 - rho));
        double averageWaitingTime = averageNumberInQueue / lam;
        double averageSystemTime = averageWaitingTime + 1 / mu;
        double averageNumberInSystem = lam * averageSystemTime;

        QueueModelResult result = new QueueModelResult { Model = _model };
        QueueMath.SetBasicAssumptions(result, "Poisson", _serviceLabel, 1, "Unlimited", "Exact (Pollaczek-Khinchine)");

        result.Input["arrival_rate"] = lam;
        result.Input["service_rate"] = mu;
        result.Input["service_scv"] = _serviceScv;
        result.Input["utilization"] = PyMath.Round(rho, 6);

        result.Metrics["probability_empty"] = PyMath.Round(1 - rho, 6);
        result.Metrics["probability_wait"] = PyMath.Round(rho, 6);
        result.Metrics["average_number_in_queue"] = PyMath.Round(averageNumberInQueue, 6);
        result.Metrics["average_number_in_system"] = PyMath.Round(averageNumberInSystem, 6);
        result.Metrics["average_waiting_time"] = PyMath.Round(averageWaitingTime, 6);
        result.Metrics["average_system_time"] = PyMath.Round(averageSystemTime, 6);
        result.Metrics["throughput"] = lam;

        return result;
    }
}

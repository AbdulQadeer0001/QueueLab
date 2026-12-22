using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

/// <summary>
/// Analytical M/M/∞ queue (infinite servers, no waiting): every customer starts service immediately, so the number
/// in the system is Poisson distributed with mean a = λ/μ.
/// </summary>
public sealed class MMInfQueue
{
    private readonly double _arrivalRate;
    private readonly double _serviceRate;

    public MMInfQueue(double arrivalRate, double serviceRate)
    {
        _arrivalRate = arrivalRate;
        _serviceRate = serviceRate;

        QueueMath.RequirePositive(arrivalRate, "Arrival rate");
        QueueMath.RequirePositive(serviceRate, "Service rate");
    }

    public QueueModelResult Calculate()
    {
        double lam = _arrivalRate;
        double mu = _serviceRate;
        double a = lam / mu;

        QueueModelResult result = new QueueModelResult { Model = "M/M/inf" };
        QueueMath.SetBasicAssumptions(result, "Poisson", "Exponential", "Infinite", "Not applicable (nobody waits)", "Exact");

        result.Input["arrival_rate"] = lam;
        result.Input["service_rate_per_server"] = mu;
        result.Input["offered_load"] = PyMath.Round(a, 6);

        result.Metrics["probability_empty"] = PyMath.Round(Math.Exp(-a), 6);
        result.Metrics["probability_wait"] = 0.0;
        result.Metrics["average_number_in_queue"] = 0.0;
        result.Metrics["average_number_in_system"] = PyMath.Round(a, 6);
        result.Metrics["average_waiting_time"] = 0.0;
        result.Metrics["average_system_time"] = PyMath.Round(1 / mu, 6);
        result.Metrics["throughput"] = lam;

        return result;
    }
}

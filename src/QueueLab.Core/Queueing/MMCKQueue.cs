using QueueLab.Core.Common;

namespace QueueLab.Core.Queueing;

/// <summary>
/// Analytical M/M/c/K queue: Poisson arrivals, c exponential servers and room for at most K customers in total
/// (in service + waiting). Arrivals that find the system full are lost. There is no stability condition (offered
/// load may exceed capacity). K = c is the Erlang-B loss system (M/M/c/c); c = 1 is M/M/1/K.
/// </summary>
public sealed class MMCKQueue
{
    private readonly double _arrivalRate;
    private readonly double _serviceRate;
    private readonly int _serverCount;
    private readonly int _capacity;

    public MMCKQueue(double arrivalRate, double serviceRate, int serverCount, int capacity)
    {
        _arrivalRate = arrivalRate;
        _serviceRate = serviceRate;
        _serverCount = serverCount;
        _capacity = capacity;

        QueueMath.RequirePositive(arrivalRate, "Arrival rate");
        QueueMath.RequirePositive(serviceRate, "Service rate");
        QueueMath.RequireCount(serverCount, "Server count");
        QueueMath.RequireCount(capacity, "Capacity");

        if (capacity < serverCount)
        {
            throw new ValueError("Capacity K must be at least the number of servers c.");
        }
    }

    public string ModelName
    {
        get
        {
            if (_serverCount == 1)
            {
                return "M/M/1/K";
            }

            return _capacity == _serverCount ? "M/M/c/c" : "M/M/c/K";
        }
    }

    public QueueModelResult Calculate()
    {
        double lam = _arrivalRate;
        double mu = _serviceRate;
        int c = _serverCount;
        int k = _capacity;
        double a = lam / mu;

        // log p_n up to a constant: p_n = p_(n-1) · a / min(n, c)
        double[] logWeights = new double[k + 1];
        logWeights[0] = 0.0;
        for (int n = 1; n <= k; n++)
        {
            logWeights[n] = logWeights[n - 1] + Math.Log(a) - Math.Log(Math.Min(n, c));
        }

        double[] p = QueueMath.NormalizeLogWeights(logWeights);

        double numberInSystem = 0.0;
        double numberInQueue = 0.0;
        double admitted = 0.0; // P(an arrival is not blocked) = p_0 + ... + p_(K-1)
        double waitWithoutBlocking = 0.0; // P(all servers busy but there is room) = p_c + ... + p_(K-1)
        for (int n = 0; n <= k; n++)
        {
            numberInSystem += n * p[n];
            if (n > c)
            {
                numberInQueue += (n - c) * p[n];
            }

            if (n < k)
            {
                admitted += p[n];
                if (n >= c)
                {
                    waitWithoutBlocking += p[n];
                }
            }
        }

        double blocking = p[k];
        double effectiveArrivalRate = lam * admitted;
        double averageSystemTime = numberInSystem / effectiveArrivalRate;
        double averageWaitingTime = numberInQueue / effectiveArrivalRate;
        double utilization = effectiveArrivalRate / (c * mu);

        QueueModelResult result = new QueueModelResult { Model = ModelName };
        QueueMath.SetBasicAssumptions(result, "Poisson", "Exponential", c, k + " customers in total", "Exact");
        result.Assumptions["blocked_customers"] = "Lost";

        result.Input["arrival_rate"] = lam;
        result.Input["service_rate_per_server"] = mu;
        result.Input["server_count"] = c;
        result.Input["capacity"] = k;
        result.Input["offered_load"] = PyMath.Round(a, 6);
        result.Input["utilization"] = PyMath.Round(utilization, 6);

        result.Metrics["probability_empty"] = PyMath.Round(p[0], 6);
        result.Metrics["probability_blocking"] = PyMath.Round(blocking, 6);
        if (k > c)
        {
            result.Metrics["probability_wait"] = PyMath.Round(waitWithoutBlocking, 6);
        }

        result.Metrics["average_number_in_queue"] = PyMath.Round(numberInQueue, 6);
        result.Metrics["average_number_in_system"] = PyMath.Round(numberInSystem, 6);
        result.Metrics["average_waiting_time"] = PyMath.Round(averageWaitingTime, 6);
        result.Metrics["average_system_time"] = PyMath.Round(averageSystemTime, 6);
        result.Metrics["effective_arrival_rate"] = PyMath.Round(effectiveArrivalRate, 6);
        result.Metrics["throughput"] = PyMath.Round(effectiveArrivalRate, 6);

        return result;
    }
}

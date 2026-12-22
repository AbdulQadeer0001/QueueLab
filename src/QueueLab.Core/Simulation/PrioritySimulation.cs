using QueueLab.Core.Common;
using QueueLab.Core.Models;
using QueueLab.Core.Statistics;

namespace QueueLab.Core.Simulation;

/// <summary>
/// Non-preemptive two-class priority queue. A free server takes the earliest waiting priority customer,
/// otherwise the earliest waiting regular customer. A service in progress is never interrupted.
/// </summary>
public static class PrioritySimulation
{
    public static SimulationResult Run(IReadOnlyList<ISimCustomer> customers, int serverCount, IReadOnlySet<string> priorityIds)
    {
        if (serverCount < 1 || serverCount > MultiServerSimulation.MaxServers)
        {
            throw new ValueError("Server count is out of range.");
        }

        List<ISimCustomer> arrivals = customers
            .Where(c => c.ArrivalMin.HasValue && c.ServiceTimeMin.HasValue)
            .OrderBy(c => c.ArrivalMin!.Value)
            .ToList();
        if (arrivals.Count == 0)
        {
            throw new ValueError("No customers available for simulation.");
        }

        double[] free = new double[serverCount];
        double[] idle = new double[serverCount];
        Queue<ISimCustomer> high = new Queue<ISimCustomer>();
        Queue<ISimCustomer> low = new Queue<ISimCustomer>();
        List<CustomerSimulationResult> results = new List<CustomerSimulationResult>();
        int next = 0;

        while (results.Count < arrivals.Count)
        {
            int server = 0;
            for (int i = 1; i < serverCount; i++)
            {
                if (free[i] < free[server])
                {
                    server = i;
                }
            }

            double now = free[server];
            if (high.Count == 0 && low.Count == 0)
            {
                now = Math.Max(now, arrivals[next].ArrivalMin!.Value);
            }

            while (next < arrivals.Count && arrivals[next].ArrivalMin!.Value <= now)
            {
                ISimCustomer arrived = arrivals[next++];
                (priorityIds.Contains(arrived.CustomerId) ? high : low).Enqueue(arrived);
            }

            ISimCustomer customer = high.Count > 0 ? high.Dequeue() : low.Dequeue();
            double arrival = customer.ArrivalMin!.Value;
            double service = customer.ServiceTimeMin!.Value;
            if (service < 0)
            {
                throw new ValueError("Negative service time for customer " + customer.CustomerId + ".");
            }

            double gap = now - free[server];
            idle[server] += gap;
            free[server] = now + service;

            results.Add(new CustomerSimulationResult
            {
                CustomerId = customer.CustomerId,
                ArrivalTime = PyMath.Round(arrival, 3),
                ServiceTime = PyMath.Round(service, 3),
                ServiceStart = PyMath.Round(now, 3),
                ServiceEnd = PyMath.Round(now + service, 3),
                WaitingTime = PyMath.Round(now - arrival, 3),
                SystemTime = PyMath.Round(now + service - arrival, 3),
                ServerId = server + 1,
                ServerIdleTime = PyMath.Round(gap, 3),
            });
        }

        return SimulationSummary.Build(
            serverCount > 1 ? "multi_server" : "single_server",
            serverCount,
            results.OrderBy(r => r.ArrivalTime).ToList(),
            PyMath.Sum(idle));
    }
}

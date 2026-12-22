using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using QueueLab.Core.Common;
using QueueLab.Core.Queueing;
using Xunit;

namespace QueueLab.Tests;

/// <summary>
/// Priority queue tests. Expected numbers come from an independent Python implementation of the formulas
/// (Cobham / preemptive-resume for one server, the M/M/c conservation results, Allen–Cunneen for G/G).
/// </summary>
public class PriorityQueueTests
{
    private static void Close(double expected, double actual)
    {
        Assert.Equal(expected, actual, 5);
    }

    private static List<PriorityClassSpec> Markov(int servers, double serviceRate, params double[] arrivalRates)
    {
        List<PriorityClassSpec> classes = new List<PriorityClassSpec>();
        foreach (double rate in arrivalRates)
        {
            classes.Add(new PriorityClassSpec(rate, serviceRate));
        }

        return classes;
    }

    [Fact]
    public void Mm1NonPreemptiveMatchesCobham()
    {
        QueueModelResult result = new PriorityQueueModel(1, PriorityDiscipline.NonPreemptive, new List<PriorityClassSpec>
        {
            new PriorityClassSpec(1, 5),
            new PriorityClassSpec(2, 5),
        }).Calculate();

        Assert.Equal("M/M/1 priority", result.Model);
        Assert.Equal("Exact", result.Assumptions["solution_method"]);
        Close(0.15, result.Classes![0]["average_waiting_time"]);
        Close(0.375, result.Classes[1]["average_waiting_time"]);
        Close(0.35, result.Classes[0]["average_system_time"]);
        Close(0.575, result.Classes[1]["average_system_time"]);
        Close(0.6, result.Input["utilization"]);

        // With equal service rates the priority rule only redistributes the wait: the average equals M/M/1's 0.3.
        Close(0.3, result.Metrics["average_waiting_time"]);
    }

    [Fact]
    public void Mm1PreemptiveGivesTheTopClassAnMm1OfItsOwn()
    {
        QueueModelResult result = new PriorityQueueModel(1, PriorityDiscipline.PreemptiveResume, new List<PriorityClassSpec>
        {
            new PriorityClassSpec(1, 5),
            new PriorityClassSpec(2, 5),
        }).Calculate();

        // Class 1 never notices class 2: T = 1 / (μ - λ1) = 0.25.
        Close(0.25, result.Classes![0]["average_system_time"]);
        Close(0.05, result.Classes[0]["average_waiting_time"]);
        Close(0.625, result.Classes[1]["average_system_time"]);
        Close(0.425, result.Classes[1]["average_waiting_time"]);
    }

    [Fact]
    public void Mg1PriorityUsesEachClassesOwnServiceDistribution()
    {
        List<PriorityClassSpec> classes = new List<PriorityClassSpec>
        {
            new PriorityClassSpec(0.5, 2, 1.0, 0.0),
            new PriorityClassSpec(0.4, 1.5, 1.0, 2.0),
        };

        QueueModelResult nonPreemptive = new PriorityQueueModel(1, PriorityDiscipline.NonPreemptive, classes).Calculate();
        Assert.Equal("M/G/1 priority", nonPreemptive.Model);
        Assert.Equal("Exact", nonPreemptive.Assumptions["solution_method"]);
        Close(0.438889, nonPreemptive.Classes![0]["average_waiting_time"]);
        Close(0.908046, nonPreemptive.Classes[1]["average_waiting_time"]);

        QueueModelResult preemptive = new PriorityQueueModel(1, PriorityDiscipline.PreemptiveResume, classes).Calculate();
        Close(0.583333, preemptive.Classes![0]["average_system_time"]);
        Close(1.796935, preemptive.Classes[1]["average_system_time"]);
    }

    [Fact]
    public void MmcNonPreemptiveIsExactAndConservesTheAverageWait()
    {
        QueueModelResult result = new PriorityQueueModel(2, PriorityDiscipline.NonPreemptive, Markov(2, 2, 1, 1, 0.8)).Calculate();

        Assert.Equal("M/M/c priority", result.Model);
        Assert.Equal("Exact", result.Assumptions["solution_method"]);
        Close(0.192157, result.Classes![0]["average_waiting_time"]);
        Close(0.384314, result.Classes[1]["average_waiting_time"]);
        Close(0.960784, result.Classes[2]["average_waiting_time"]);

        // The arrival-weighted average must equal the plain M/M/2 queue's Wq.
        double fcfs = new MMCQueue(2.8, 2, 2).Calculate().Metrics["average_waiting_time"];
        Close(fcfs, result.Metrics["average_waiting_time"]);
    }

    [Fact]
    public void MmcPreemptiveMatchesTheAggregateSystems()
    {
        QueueModelResult result = new PriorityQueueModel(2, PriorityDiscipline.PreemptiveResume, Markov(2, 2, 1, 1, 0.8)).Calculate();

        Close(0.533333, result.Classes![0]["average_system_time"]);
        Close(0.8, result.Classes[1]["average_system_time"]);
        Close(1.764706, result.Classes[2]["average_system_time"]);

        // The top class sees a plain M/M/2 queue with λ = 1.
        double alone = new MMCQueue(1, 2, 2).Calculate().Metrics["average_system_time"];
        Close(alone, result.Classes[0]["average_system_time"]);
    }

    [Fact]
    public void GgPriorityIsAnApproximationAndSaysSo()
    {
        List<PriorityClassSpec> classes = new List<PriorityClassSpec>
        {
            new PriorityClassSpec(1, 2, 2.0, 0.5),
            new PriorityClassSpec(1, 2, 0.5, 0.5),
        };

        QueueModelResult nonPreemptive = new PriorityQueueModel(2, PriorityDiscipline.NonPreemptive, classes).Calculate();
        Assert.Equal("G/G/c priority", nonPreemptive.Model);
        Assert.StartsWith("Approximation", (string)nonPreemptive.Assumptions["solution_method"]);
        Close(0.097222, nonPreemptive.Classes![0]["average_waiting_time"]);
        Close(0.194444, nonPreemptive.Classes[1]["average_waiting_time"]);

        QueueModelResult preemptive = new PriorityQueueModel(2, PriorityDiscipline.PreemptiveResume, classes).Calculate();
        Close(0.541667, preemptive.Classes![0]["average_system_time"]);
        Close(0.75, preemptive.Classes[1]["average_system_time"]);
    }

    [Fact]
    public void Gg1NonPreemptiveUsesKingmanOnTheAggregate()
    {
        List<PriorityClassSpec> classes = new List<PriorityClassSpec>
        {
            new PriorityClassSpec(0.3, 1, 2.0, 0.5),
            new PriorityClassSpec(0.4, 1, 0.5, 2.0),
        };

        QueueModelResult result = new PriorityQueueModel(1, PriorityDiscipline.NonPreemptive, classes).Calculate();
        Assert.Equal("G/G/1 priority", result.Model);
        Close(1.25, result.Classes![0]["average_waiting_time"]);
        Close(4.166667, result.Classes[1]["average_waiting_time"]);
    }

    [Fact]
    public void SingleClassReducesToTheFcfsQueue()
    {
        QueueModelResult single = new PriorityQueueModel(2, PriorityDiscipline.NonPreemptive, Markov(2, 5, 4)).Calculate();
        QueueModelResult plain = new MMCQueue(4, 5, 2).Calculate();
        Close(plain.Metrics["average_waiting_time"], single.Metrics["average_waiting_time"]);

        QueueModelResult preemptive = new PriorityQueueModel(2, PriorityDiscipline.PreemptiveResume, Markov(2, 5, 4)).Calculate();
        Close(plain.Metrics["average_system_time"], preemptive.Metrics["average_system_time"]);
    }

    [Fact]
    public void LowerPrioritiesWaitLonger()
    {
        QueueModelResult result = new PriorityQueueModel(3, PriorityDiscipline.NonPreemptive, Markov(3, 1, 0.5, 0.5, 0.5, 0.5, 0.5)).Calculate();

        for (int i = 1; i < result.Classes!.Count; i++)
        {
            Assert.True(result.Classes[i]["average_waiting_time"] > result.Classes[i - 1]["average_waiting_time"]);
        }
    }

    [Fact]
    public void InvalidInputIsRejected()
    {
        Assert.Throws<ValueError>(() => new PriorityQueueModel(1, PriorityDiscipline.NonPreemptive, new List<PriorityClassSpec>()));
        Assert.Throws<ValueError>(() => new PriorityQueueModel(1, PriorityDiscipline.NonPreemptive, Markov(1, 1, 0.6, 0.5)));
        Assert.Throws<ValueError>(() => new PriorityQueueModel(0, PriorityDiscipline.NonPreemptive, Markov(1, 1, 0.5)));
        Assert.Throws<ValueError>(() => new PriorityClassSpec(0, 1));
        Assert.Throws<ValueError>(() => new PriorityClassSpec(1, 1, -1, 1));
    }

    public sealed class ApiTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly WebApplicationFactory<Program> _factory;

        public ApiTests(WebApplicationFactory<Program> factory)
        {
            _factory = factory;
        }

        private async Task<(HttpStatusCode status, JsonElement body)> Post(string json)
        {
            HttpClient client = _factory.CreateClient();
            HttpResponseMessage response = await client.PostAsync("/api/queueing/priority", new StringContent(json, Encoding.UTF8, "application/json"));
            string text = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
        }

        [Fact]
        public async Task ReturnsPerClassResults()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "{\"discipline\": \"non_preemptive\", \"classes\": ["
                + "{\"arrival_rate\": 1, \"service_rate\": 5}, {\"arrival_rate\": 2, \"service_rate\": 5}]}");

            Assert.Equal(HttpStatusCode.OK, status);
            JsonElement result = body.GetProperty("result");
            Assert.Equal("M/M/1 priority", result.GetProperty("model").GetString());
            Assert.Equal(2, result.GetProperty("classes").GetArrayLength());
            Assert.Equal(0.375, result.GetProperty("classes")[1].GetProperty("average_waiting_time").GetDouble(), 6);
        }

        [Fact]
        public async Task AcceptsVariabilityAndServers()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "{\"server_count\": 2, \"discipline\": \"preemptive_resume\", \"classes\": ["
                + "{\"arrival_rate\": 1, \"service_rate\": 2, \"arrival_scv\": 2, \"service_cv\": 0.7071067811865476},"
                + "{\"arrival_rate\": 1, \"service_rate\": 2, \"arrival_scv\": 0.5, \"service_scv\": 0.5}]}");

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal("G/G/c priority", body.GetProperty("result").GetProperty("model").GetString());
        }

        [Fact]
        public async Task ExplainsWhichClassIsWrong()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "{\"discipline\": \"non_preemptive\", \"classes\": ["
                + "{\"arrival_rate\": 1, \"service_rate\": 5}, {\"arrival_rate\": 2}]}");

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.StartsWith("Class 2:", body.GetProperty("message").GetString());
        }

        [Fact]
        public async Task RequiresADiscipline()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "{\"classes\": [{\"arrival_rate\": 1, \"service_rate\": 5}]}");

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal("error", body.GetProperty("status").GetString());
        }
    }
}

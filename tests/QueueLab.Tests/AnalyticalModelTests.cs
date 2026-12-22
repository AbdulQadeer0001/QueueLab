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
/// Tests for the additional analytical models. Expected numbers were computed independently with a short Python
/// script (direct state probabilities / textbook formulas), then rounded to 6 decimals like the models do.
/// </summary>
public class AnalyticalModelTests
{
    private const int Precision = 5;

    private static void Close(double expected, double actual)
    {
        Assert.Equal(expected, actual, Precision);
    }

    // ------------------------------------------------------ finite capacity

    [Fact]
    public void ErlangBMatchesTheKnownBlockingProbability()
    {
        // 5 Erlangs offered to 5 lines: the classic B(5, 5) = 0.2849
        QueueModelResult result = new MMCKQueue(5, 1, 5, 5).Calculate();

        Assert.Equal("M/M/c/c", result.Model);
        Close(0.284868, result.Metrics["probability_blocking"]);
        Close(0.010939, result.Metrics["probability_empty"]);
        Close(3.575661, result.Metrics["throughput"]);
        Close(0.715132, result.Input["utilization"]);
        Close(0.0, result.Metrics["average_number_in_queue"]);
        Close(1.0, result.Metrics["average_system_time"]);
        Assert.False(result.Metrics.ContainsKey("probability_wait"));
    }

    [Fact]
    public void Mm1kMatchesTheClosedForm()
    {
        QueueModelResult result = new MMCKQueue(4, 5, 1, 3).Calculate();

        Assert.Equal("M/M/1/K", result.Model);
        Close(0.338753, result.Metrics["probability_empty"]);
        Close(0.173442, result.Metrics["probability_blocking"]);
        Close(1.224932, result.Metrics["average_number_in_system"]);
        Close(0.563686, result.Metrics["average_number_in_queue"]);
        Close(3.306233, result.Metrics["effective_arrival_rate"]);
        Close(0.370492, result.Metrics["average_system_time"]);
        Close(0.170492, result.Metrics["average_waiting_time"]);
    }

    [Fact]
    public void Mm1kHandlesUtilizationOfExactlyOne()
    {
        // ρ = 1: every state 0..K is equally likely.
        QueueModelResult result = new MMCKQueue(1, 1, 1, 4).Calculate();

        Close(0.2, result.Metrics["probability_empty"]);
        Close(0.2, result.Metrics["probability_blocking"]);
        Close(2.0, result.Metrics["average_number_in_system"]);
        Close(2.5, result.Metrics["average_system_time"]);
        Close(1.5, result.Metrics["average_waiting_time"]);
    }

    [Fact]
    public void MmckMatchesDirectStateProbabilities()
    {
        QueueModelResult result = new MMCKQueue(4, 5, 2, 4).Calculate();

        Assert.Equal("M/M/c/K", result.Model);
        Close(0.434934, result.Metrics["probability_empty"]);
        Close(0.022269, result.Metrics["probability_blocking"]);
        Close(0.882394, result.Metrics["average_number_in_system"]);
        Close(0.100209, result.Metrics["average_number_in_queue"]);
        Close(0.225623, result.Metrics["average_system_time"]);
        Close(0.025623, result.Metrics["average_waiting_time"]);
    }

    [Fact]
    public void FiniteCapacityModelsAcceptOverloadAndLargeSizes()
    {
        // Offered load 50 Erlangs on 10 servers with room for 5000 customers: must not overflow.
        QueueModelResult result = new MMCKQueue(50, 1, 10, 5000).Calculate();

        Assert.True(result.Metrics["probability_blocking"] > 0.7);
        Assert.True(result.Input["utilization"] > 0.99);
        Assert.True(double.IsFinite(result.Metrics["average_system_time"]));
    }

    [Fact]
    public void LittlesLawHoldsForFiniteCapacity()
    {
        QueueModelResult result = new MMCKQueue(3.7, 1.2, 3, 9).Calculate();

        double lambdaEff = result.Metrics["effective_arrival_rate"];
        Assert.Equal(
            result.Metrics["average_number_in_system"],
            lambdaEff * result.Metrics["average_system_time"],
            3);
        Assert.Equal(
            result.Metrics["average_number_in_queue"],
            lambdaEff * result.Metrics["average_waiting_time"],
            3);
    }

    // ------------------------------------------------------------ M/M/inf

    [Fact]
    public void MmInfinityIsPoisson()
    {
        QueueModelResult result = new MMInfQueue(2, 1).Calculate();

        Assert.Equal("M/M/inf", result.Model);
        Close(0.135335, result.Metrics["probability_empty"]);
        Close(2.0, result.Metrics["average_number_in_system"]);
        Close(1.0, result.Metrics["average_system_time"]);
        Close(0.0, result.Metrics["average_waiting_time"]);
    }

    // ------------------------------------------------------ finite source

    [Fact]
    public void MachineRepairModelMatchesDirectStateProbabilities()
    {
        QueueModelResult result = new MMCNQueue(0.1, 1, 2, 5).Calculate();

        Assert.Equal("M/M/c//N", result.Model);
        Close(0.618592, result.Metrics["probability_empty"]);
        Close(0.464794, result.Metrics["average_number_in_system"]);
        Close(0.011274, result.Metrics["average_number_in_queue"]);
        Close(0.453521, result.Metrics["effective_arrival_rate"]);
        Close(1.024858, result.Metrics["average_system_time"]);
        Close(0.024858, result.Metrics["average_waiting_time"]);
        Close(0.226760, result.Input["utilization"]);
        Close(0.045216, result.Metrics["probability_wait"]);
    }

    [Fact]
    public void SingleRepairmanExample()
    {
        QueueModelResult result = new MMCNQueue(1.0 / 3.0, 1, 1, 3).Calculate();

        Assert.Equal("M/M/1//N", result.Model);
        Close(0.346154, result.Metrics["probability_empty"]);
        Close(1.038462, result.Metrics["average_number_in_system"]);
        Close(1.588235, result.Metrics["average_system_time"]);
    }

    // --------------------------------------------------------------- M/G/1

    [Fact]
    public void Mg1ReducesToMm1ForExponentialService()
    {
        QueueModelResult general = new MG1Queue(4, 5, 1.0).Calculate();
        QueueModelResult markov = new MM1Queue(4, 5).Calculate();

        Assert.Equal("M/G/1", general.Model);
        Close(markov.Metrics["average_waiting_time"], general.Metrics["average_waiting_time"]);
        Close(markov.Metrics["average_number_in_system"], general.Metrics["average_number_in_system"]);
        Close(markov.Metrics["probability_empty"], general.Metrics["probability_empty"]);
    }

    [Fact]
    public void Md1WaitsHalfAsLongAsMm1()
    {
        QueueModelResult result = MG1Queue.Deterministic(4, 5).Calculate();

        Assert.Equal("M/D/1", result.Model);
        Close(0.4, result.Metrics["average_waiting_time"]);
        Close(0.6, result.Metrics["average_system_time"]);
        Close(1.6, result.Metrics["average_number_in_queue"]);
        Close(2.4, result.Metrics["average_number_in_system"]);
    }

    [Fact]
    public void Mek1UsesTheErlangVariability()
    {
        QueueModelResult result = MG1Queue.Erlang(4, 5, 2).Calculate();

        Assert.Equal("M/E2/1", result.Model);
        Close(0.6, result.Metrics["average_waiting_time"]);
        Close(3.2, result.Metrics["average_number_in_system"]);
    }

    // ------------------------------------------------------- G/G/1, G/G/c

    [Fact]
    public void Gg1UsesKingmansFormula()
    {
        QueueModelResult result = new GGCQueue(4, 5, 1, 2.0, 0.5).Calculate();

        Assert.Equal("G/G/1", result.Model);
        Close(1.0, result.Metrics["average_waiting_time"]);
        Close(1.2, result.Metrics["average_system_time"]);
        Close(4.0, result.Metrics["average_number_in_queue"]);
        Close(4.8, result.Metrics["average_number_in_system"]);
        Close(0.2, result.Metrics["probability_empty"]);
    }

    [Fact]
    public void GgcIsExactForMmc()
    {
        QueueModelResult approx = new GGCQueue(4, 5, 2, 1.0, 1.0).Calculate();
        QueueModelResult exact = new MMCQueue(4, 5, 2).Calculate();

        Close(exact.Metrics["probability_wait"], approx.Metrics["probability_wait"]);
        Close(exact.Metrics["average_number_in_queue"], approx.Metrics["average_number_in_queue"]);
        Close(exact.Metrics["average_waiting_time"], approx.Metrics["average_waiting_time"]);
        Close(exact.Metrics["average_system_time"], approx.Metrics["average_system_time"]);
        Close(exact.Metrics["average_number_in_system"], approx.Metrics["average_number_in_system"]);
    }

    [Fact]
    public void MgcHalvesTheQueueForDeterministicService()
    {
        QueueModelResult result = new GGCQueue(4, 5, 2, 1.0, 0.0).Calculate();

        Assert.Equal("M/G/c", result.Model);
        Close(0.228571, result.Metrics["probability_wait"]);
        Close(0.07619, result.Metrics["average_number_in_queue"]);
        Close(0.019048, result.Metrics["average_waiting_time"]);
        Close(0.219048, result.Metrics["average_system_time"]);
        Close(0.87619, result.Metrics["average_number_in_system"]);
    }

    // --------------------------------------------------------------- G/M/1

    [Fact]
    public void Gm1WithExponentialArrivalsIsMm1()
    {
        QueueModelResult result = new GM1Queue(4, 5, ArrivalPattern.Exponential).Calculate();

        Close(0.8, result.Metrics["probability_wait"]);
        Close(0.8, result.Metrics["average_waiting_time"]);
        Close(1.0, result.Metrics["average_system_time"]);
    }

    [Fact]
    public void Dm1MatchesTheRootOfTheGm1Equation()
    {
        QueueModelResult result = new GM1Queue(4, 5, ArrivalPattern.Deterministic).Calculate();

        Assert.Equal("D/M/1", result.Model);
        Close(0.62863, result.Metrics["probability_wait"]);
        Close(0.338546, result.Metrics["average_waiting_time"]);
        Close(0.538546, result.Metrics["average_system_time"]);
    }

    [Fact]
    public void Ek1M1MatchesTheRootOfTheGm1Equation()
    {
        QueueModelResult result = new GM1Queue(4, 5, ArrivalPattern.Erlang, 2).Calculate();

        Assert.Equal("E2/M/1", result.Model);
        Close(0.739853, result.Metrics["probability_wait"]);
        Close(0.568796, result.Metrics["average_waiting_time"]);
        Close(0.768796, result.Metrics["average_system_time"]);
    }

    [Fact]
    public void Gm1StaysAccurateNearFullUtilization()
    {
        // ρ = 0.999999: the exponential case must still give W = 1 / (μ - λ) = 1,000,000.
        QueueModelResult result = new GM1Queue(0.999999, 1, ArrivalPattern.Exponential).Calculate();
        Assert.InRange(result.Metrics["average_system_time"], 999_000.0, 1_001_000.0);
    }

    // ----------------------------------------------------------- validation

    [Fact]
    public void InvalidParametersAreRejected()
    {
        Assert.Throws<ValueError>(() => new MG1Queue(5, 4, 1.0));
        Assert.Throws<ValueError>(() => new MG1Queue(1, 2, -0.1));
        Assert.Throws<ValueError>(() => MG1Queue.Erlang(1, 2, 0));
        Assert.Throws<ValueError>(() => new GGCQueue(11, 5, 2, 1.0, 1.0));
        Assert.Throws<ValueError>(() => new GGCQueue(1, 2, 0, 1.0, 1.0));
        Assert.Throws<ValueError>(() => new GGCQueue(1, 2, 1, double.NaN, 1.0));
        Assert.Throws<ValueError>(() => new GM1Queue(5, 4, ArrivalPattern.Deterministic));
        Assert.Throws<ValueError>(() => new MMCKQueue(1, 1, 3, 2));
        Assert.Throws<ValueError>(() => new MMCKQueue(1, 1, 0, 2));
        Assert.Throws<ValueError>(() => new MMCNQueue(1, 1, 1, 0));
        Assert.Throws<ValueError>(() => new MMInfQueue(0, 1));
    }

    // ------------------------------------------------------------------ API

    public sealed class ApiTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly WebApplicationFactory<Program> _factory;

        public ApiTests(WebApplicationFactory<Program> factory)
        {
            _factory = factory;
        }

        private async Task<(HttpStatusCode status, JsonElement body)> Post(string path, string json)
        {
            HttpClient client = _factory.CreateClient();
            HttpResponseMessage response = await client.PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));
            string text = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
        }

        [Fact]
        public async Task Mg1RouteReturnsTheSameShapeAsMm1()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/queueing/mg1",
                "{\"arrival_rate\": 4, \"service_rate\": 5, \"service_cv\": 0}");

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal("success", body.GetProperty("status").GetString());
            JsonElement result = body.GetProperty("result");
            Assert.Equal("M/G/1", result.GetProperty("model").GetString());
            Assert.Equal(0.4, result.GetProperty("metrics").GetProperty("average_waiting_time").GetDouble(), 6);
        }

        [Fact]
        public async Task ServiceVarianceIsConvertedToScv()
        {
            // mean service time 0.2, variance 0.04 -> SCV 1 -> same as M/M/1 (Wq = 0.8)
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/queueing/mgc",
                "{\"arrival_rate\": 4, \"service_rate\": 5, \"server_count\": 1, \"service_variance\": 0.04}");

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(
                0.8,
                body.GetProperty("result").GetProperty("metrics").GetProperty("average_waiting_time").GetDouble(),
                6);
        }

        [Fact]
        public async Task Ggc_RequiresBothVariabilities()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/queueing/ggc",
                "{\"arrival_rate\": 4, \"service_rate\": 5, \"server_count\": 2, \"service_scv\": 1}");

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal("error", body.GetProperty("status").GetString());
        }

        [Fact]
        public async Task ErlangBRouteReportsBlocking()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/queueing/erlang-b",
                "{\"arrival_rate\": 5, \"service_rate\": 1, \"server_count\": 5}");

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(
                0.284868,
                body.GetProperty("result").GetProperty("metrics").GetProperty("probability_blocking").GetDouble(),
                5);
        }

        [Fact]
        public async Task Gm1RouteRejectsUnknownDistributions()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/queueing/gm1",
                "{\"arrival_rate\": 4, \"service_rate\": 5, \"arrival_distribution\": \"weibull\"}");

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal("Unsupported arrival distribution.", body.GetProperty("message").GetString());
        }

        [Fact]
        public async Task UnstableModelsReturn400()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/queueing/mg1",
                "{\"arrival_rate\": 6, \"service_rate\": 5, \"service_scv\": 1}");

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal("error", body.GetProperty("status").GetString());
        }

        [Fact]
        public async Task ModelCatalogueListsEveryRoute()
        {
            HttpClient client = _factory.CreateClient();
            string text = await client.GetStringAsync("/api/queueing/models");
            JsonElement models = JsonDocument.Parse(text).RootElement.GetProperty("models");

            Assert.True(models.GetArrayLength() >= 14);
        }
    }
}

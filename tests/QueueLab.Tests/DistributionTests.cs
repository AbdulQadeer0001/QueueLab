using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using QueueLab.Core.Common;
using QueueLab.Core.Models;
using QueueLab.Core.Queueing;
using QueueLab.Core.Services;
using QueueLab.Core.Simulation;
using Xunit;

namespace QueueLab.Tests;

/// <summary>
/// Tests for the extra simulation distributions (uniform, Erlang, gamma, lognormal, hyperexponential).
/// The statistical tolerances were chosen after running the same algorithms and seeds in Python with large margins.
/// </summary>
public class DistributionTests
{
    private static (double mean, double scv) Moments(TimeDistribution distribution, double rate, int count)
    {
        PythonRandom rng = new PythonRandom(42);
        Func<PythonRandom, double> sample = distribution.CreateSampler(rate);

        double sum = 0.0;
        double sumOfSquares = 0.0;
        for (int i = 0; i < count; i++)
        {
            double x = sample(rng);
            sum += x;
            sumOfSquares += x * x;
        }

        double mean = sum / count;
        double variance = sumOfSquares / count - mean * mean;
        return (mean, variance / (mean * mean));
    }

    public static IEnumerable<object[]> Distributions()
    {
        yield return new object[] { TimeDistribution.UniformDistribution, 0.5, 1.0 / 3.0 };
        yield return new object[] { TimeDistribution.Erlang(3), 0.8, 1.0 / 3.0 };
        yield return new object[] { TimeDistribution.Gamma(0.5), 0.8, 0.5 };
        yield return new object[] { TimeDistribution.Gamma(2.5), 0.8, 2.5 };
        yield return new object[] { TimeDistribution.LogNormal(1.0), 0.5, 1.0 };
        yield return new object[] { TimeDistribution.LogNormal(2.0), 0.5, 2.0 };
        yield return new object[] { TimeDistribution.HyperExponential(4.0), 0.8, 4.0 };
    }

    [Theory]
    [MemberData(nameof(Distributions))]
    public void SamplersHaveTheRequestedMeanAndVariability(TimeDistribution distribution, double rate, double expectedScv)
    {
        (double mean, double scv) = Moments(distribution, rate, 200_000);

        Assert.InRange(mean * rate, 0.98, 1.02);
        Assert.InRange(scv, expectedScv * 0.9, expectedScv * 1.1);
        Assert.Equal(expectedScv, distribution.Scv, 6);
    }

    [Fact]
    public void ExponentialAndDeterministicStreamsAreUnchanged()
    {
        // The new generator path must reproduce the original bool-based generator exactly.
        List<DistributionGenerator.GeneratedCustomer> oldWay = DistributionGenerator.Generate(50, 0.5, 1.0, true, false, 7);
        List<DistributionGenerator.GeneratedCustomer> newWay = DistributionGenerator.Generate(
            50, 0.5, 1.0, TimeDistribution.ExponentialDistribution, TimeDistribution.DeterministicDistribution, 7);

        for (int i = 0; i < oldWay.Count; i++)
        {
            Assert.Equal(oldWay[i].ArrivalTime, newWay[i].ArrivalTime);
            Assert.Equal(oldWay[i].ServiceTime, newWay[i].ServiceTime);
        }

        Assert.All(newWay, item => Assert.Equal(1.0, item.ServiceTime));
    }

    [Fact]
    public void SeededRunsAreReproducible()
    {
        TimeDistribution gamma = TimeDistribution.Gamma(0.7);
        List<DistributionGenerator.GeneratedCustomer> first = DistributionGenerator.Generate(100, 0.5, 1.0, gamma, gamma, 5);
        List<DistributionGenerator.GeneratedCustomer> second = DistributionGenerator.Generate(100, 0.5, 1.0, gamma, gamma, 5);

        for (int i = 0; i < first.Count; i++)
        {
            Assert.Equal(first[i].ArrivalTime, second[i].ArrivalTime);
            Assert.Equal(first[i].ServiceTime, second[i].ServiceTime);
        }
    }

    [Fact]
    public void SimulatedMek1MatchesPollaczekKhinchine()
    {
        // M/E4/1 with λ = 0.5, μ = 1: exact Wq = 0.625 (the analytical model and the simulator must agree).
        double expected = new MG1Queue(0.5, 1.0, 0.25).Calculate().Metrics["average_waiting_time"];
        Assert.Equal(0.625, expected, 6);

        List<DistributionGenerator.GeneratedCustomer> generated = DistributionGenerator.Generate(
            200_000, 0.5, 1.0, TimeDistribution.ExponentialDistribution, TimeDistribution.Erlang(4), 42);

        List<ISimCustomer> customers = new List<ISimCustomer>();
        foreach (DistributionGenerator.GeneratedCustomer item in generated)
        {
            customers.Add(item.ToSimulationCustomer());
        }

        SimulationResult result = SimulationService.Run("single_server", customers, 1);
        Assert.InRange(result.AverageWaitingTime!.Value, expected * 0.95, expected * 1.05);
    }

    // -------------------------------------------------------------- parsing

    [Fact]
    public void StringsAndObjectsAreParsed()
    {
        TimeDistribution? parsed;
        string? detail;

        Assert.True(TimeDistribution.TryParse("uniform", out parsed, out detail));
        Assert.Equal(DistributionKind.Uniform, parsed!.Kind);

        Dictionary<string, object?> erlang = new Dictionary<string, object?> { ["type"] = "erlang", ["shape"] = 3L };
        Assert.True(TimeDistribution.TryParse(erlang, out parsed, out detail));
        Assert.Equal(DistributionKind.Erlang, parsed!.Kind);
        Assert.Equal(3.0, parsed.Parameter);

        Dictionary<string, object?> lognormal = new Dictionary<string, object?> { ["type"] = "lognormal", ["scv"] = 2L };
        Assert.True(TimeDistribution.TryParse(lognormal, out parsed, out detail));
        Assert.Equal(2.0, parsed!.Scv);
    }

    [Fact]
    public void UnknownKindsHaveNoDetailAndBadParametersDo()
    {
        TimeDistribution? parsed;
        string? detail;

        Assert.False(TimeDistribution.TryParse("weibull", out parsed, out detail));
        Assert.Null(detail);

        Assert.False(TimeDistribution.TryParse(42L, out parsed, out detail));
        Assert.Null(detail);

        // Known kinds that need a parameter are rejected with an explanation.
        Assert.False(TimeDistribution.TryParse("erlang", out parsed, out detail));
        Assert.NotNull(detail);

        Dictionary<string, object?> fractionalShape = new Dictionary<string, object?> { ["type"] = "erlang", ["shape"] = 2.5 };
        Assert.False(TimeDistribution.TryParse(fractionalShape, out parsed, out detail));
        Assert.NotNull(detail);

        Dictionary<string, object?> lowHyper = new Dictionary<string, object?> { ["type"] = "hyperexponential", ["scv"] = 0.5 };
        Assert.False(TimeDistribution.TryParse(lowHyper, out parsed, out detail));
        Assert.NotNull(detail);

        Dictionary<string, object?> zeroGamma = new Dictionary<string, object?> { ["type"] = "gamma", ["scv"] = 0 };
        Assert.False(TimeDistribution.TryParse(zeroGamma, out parsed, out detail));
        Assert.NotNull(detail);
    }

    [Fact]
    public void JsonRoundTripKeepsTheDistribution()
    {
        TimeDistribution original = TimeDistribution.Erlang(5);
        TimeDistribution? parsed;
        string? detail;

        Assert.True(TimeDistribution.TryParse(original.ToJsonValue(), out parsed, out detail));
        Assert.Equal(DistributionKind.Erlang, parsed!.Kind);
        Assert.Equal(5.0, parsed.Parameter);
    }

    [Fact]
    public void GeneratorRejectsBadDistributionsWithTheOldMessages()
    {
        ValueError arrival = Assert.Throws<ValueError>(() =>
            DistributionGenerator.GenerateCustomers(10L, 0.5, 1.0, "weibull", "exponential", 1L));
        Assert.Equal("Unsupported arrival distribution.", arrival.Message);

        ValueError service = Assert.Throws<ValueError>(() =>
            DistributionGenerator.GenerateCustomers(10L, 0.5, 1.0, "exponential", "weibull", 1L));
        Assert.Equal("Unsupported service distribution.", service.Message);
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
        public async Task GenerateAndRunAcceptsObjectDistributions()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/simulation/generate-and-run",
                "{\"simulation_type\": \"single_server\", \"customer_count\": 500, \"arrival_rate\": 0.5, \"service_rate\": 1,"
                + " \"arrival_distribution\": {\"type\": \"erlang\", \"shape\": 3},"
                + " \"service_distribution\": {\"type\": \"lognormal\", \"scv\": 2}, \"seed\": 42}");

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal("success", body.GetProperty("status").GetString());
            Assert.Equal(500, body.GetProperty("customers").GetArrayLength());
            Assert.Equal(
                "erlang",
                body.GetProperty("configuration").GetProperty("arrival_distribution").GetProperty("type").GetString());
        }

        [Fact]
        public async Task MissingDistributionParameterIsExplained()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/simulation/generate-and-run",
                "{\"simulation_type\": \"single_server\", \"customer_count\": 50, \"arrival_rate\": 0.5, \"service_rate\": 1,"
                + " \"service_distribution\": {\"type\": \"erlang\"}}");

            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Contains("shape", body.GetProperty("message").GetString());
        }

        [Fact]
        public async Task ReplicateAcceptsNewDistributions()
        {
            (HttpStatusCode status, JsonElement body) = await Post(
                "/api/simulation/replicate",
                "{\"simulation_type\": \"multi_server\", \"server_count\": 2, \"customer_count\": 200, \"arrival_rate\": 1.2,"
                + " \"service_rate\": 1, \"replication_count\": 5, \"seed\": 3,"
                + " \"arrival_distribution\": {\"type\": \"hyperexponential\", \"scv\": 3}, \"service_distribution\": \"uniform\"}");

            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(5, body.GetProperty("replications").GetArrayLength());
        }
    }
}

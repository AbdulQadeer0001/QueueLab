using QueueLab.Core.Common;

namespace QueueLab.Core.Simulation;

public enum DistributionKind
{
    Exponential,
    Deterministic,
    Erlang,
    Gamma,
    Uniform,
    LogNormal,
    HyperExponential,
}

/// <summary>
/// A positive time distribution (inter-arrival or service times) described by its kind and, where needed, one shape
/// parameter. The mean is always 1 / rate, so the same rate fields keep their meaning for every kind.
/// <list type="bullet">
/// <item>exponential, deterministic, uniform (on 0 .. 2/rate): no parameter</item>
/// <item>erlang: <c>shape</c> k, a whole number (SCV = 1/k)</item>
/// <item>gamma, lognormal: <c>scv</c>, the squared coefficient of variation (&gt; 0)</item>
/// <item>hyperexponential (balanced two-phase): <c>scv</c> (≥ 1)</item>
/// </list>
/// JSON form: either a plain string (<c>"exponential"</c>) or an object such as
/// <c>{"type": "erlang", "shape": 3}</c> / <c>{"type": "lognormal", "scv": 2}</c>.
/// </summary>
public sealed class TimeDistribution
{
    public const int MaxErlangShape = 1000;

    public const string SupportedNames = "exponential, deterministic, uniform, erlang, gamma, lognormal, hyperexponential";

    private TimeDistribution(DistributionKind kind, double parameter)
    {
        Kind = kind;
        Parameter = parameter;
    }

    public DistributionKind Kind { get; }

    /// <summary>Erlang shape k, or the SCV for gamma / lognormal / hyperexponential; 0 when unused.</summary>
    public double Parameter { get; }

    public static TimeDistribution ExponentialDistribution { get; } = new TimeDistribution(DistributionKind.Exponential, 0);

    public static TimeDistribution DeterministicDistribution { get; } = new TimeDistribution(DistributionKind.Deterministic, 0);

    public static TimeDistribution UniformDistribution { get; } = new TimeDistribution(DistributionKind.Uniform, 0);

    public static TimeDistribution Erlang(int shape)
    {
        if (shape < 1 || shape > MaxErlangShape)
        {
            throw new ValueError("Erlang shape must be a whole number from 1 to " + MaxErlangShape + ".");
        }

        return new TimeDistribution(DistributionKind.Erlang, shape);
    }

    public static TimeDistribution Gamma(double scv)
    {
        RequirePositiveScv(scv, "Gamma");
        return new TimeDistribution(DistributionKind.Gamma, scv);
    }

    public static TimeDistribution LogNormal(double scv)
    {
        RequirePositiveScv(scv, "Lognormal");
        return new TimeDistribution(DistributionKind.LogNormal, scv);
    }

    public static TimeDistribution HyperExponential(double scv)
    {
        if (!double.IsFinite(scv) || scv < 1.0)
        {
            throw new ValueError("Hyperexponential scv must be a finite number of at least 1.");
        }

        return new TimeDistribution(DistributionKind.HyperExponential, scv);
    }

    private static void RequirePositiveScv(double scv, string name)
    {
        if (!double.IsFinite(scv) || scv <= 0)
        {
            throw new ValueError(name + " scv must be a finite number greater than zero.");
        }
    }

    /// <summary>Theoretical squared coefficient of variation of the distribution.</summary>
    public double Scv
    {
        get
        {
            switch (Kind)
            {
                case DistributionKind.Exponential:
                    return 1.0;
                case DistributionKind.Deterministic:
                    return 0.0;
                case DistributionKind.Uniform:
                    return 1.0 / 3.0;
                case DistributionKind.Erlang:
                    return 1.0 / Parameter;
                default:
                    return Parameter;
            }
        }
    }

    /// <summary>Short human-readable name, e.g. "Erlang-3" or "Lognormal (SCV 2)".</summary>
    public string Label
    {
        get
        {
            string scv = Parameter.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            switch (Kind)
            {
                case DistributionKind.Deterministic:
                    return "Deterministic";
                case DistributionKind.Uniform:
                    return "Uniform";
                case DistributionKind.Erlang:
                    return "Erlang-" + scv;
                case DistributionKind.Gamma:
                    return "Gamma (SCV " + scv + ")";
                case DistributionKind.LogNormal:
                    return "Lognormal (SCV " + scv + ")";
                case DistributionKind.HyperExponential:
                    return "Hyperexponential (SCV " + scv + ")";
                default:
                    return "Exponential";
            }
        }
    }

    /// <summary>The JSON representation accepted by <see cref="TryParse"/>: a string, or an object with a parameter.</summary>
    public object ToJsonValue()
    {
        Dictionary<string, object?> body = new Dictionary<string, object?>();
        switch (Kind)
        {
            case DistributionKind.Exponential:
                return "exponential";
            case DistributionKind.Deterministic:
                return "deterministic";
            case DistributionKind.Uniform:
                return "uniform";
            case DistributionKind.Erlang:
                body["type"] = "erlang";
                body["shape"] = (long)Parameter;
                return body;
            case DistributionKind.Gamma:
                body["type"] = "gamma";
                body["scv"] = Parameter;
                return body;
            case DistributionKind.LogNormal:
                body["type"] = "lognormal";
                body["scv"] = Parameter;
                return body;
            default:
                body["type"] = "hyperexponential";
                body["scv"] = Parameter;
                return body;
        }
    }

    /// <summary>
    /// Parses a JSON value. Returns false with <paramref name="detail"/> = null when the kind is not recognised at all,
    /// or false with a message in <paramref name="detail"/> when the kind is known but its parameter is missing or invalid.
    /// </summary>
    public static bool TryParse(object? value, out TimeDistribution? result, out string? detail)
    {
        result = null;
        detail = null;

        string? name;
        Dictionary<string, object?>? options = value as Dictionary<string, object?>;
        if (options != null)
        {
            name = PyTypes.Get(options, "type") as string;
        }
        else
        {
            name = value as string;
        }

        switch (name)
        {
            case "exponential":
                result = ExponentialDistribution;
                return true;
            case "deterministic":
                result = DeterministicDistribution;
                return true;
            case "uniform":
                result = UniformDistribution;
                return true;
            case "erlang":
            {
                object? shape = options == null ? null : PyTypes.Get(options, "shape");
                if (shape == null || !PyTypes.IsInt(shape))
                {
                    detail = "An erlang distribution needs a whole-number shape, e.g. {\"type\": \"erlang\", \"shape\": 3}.";
                    return false;
                }

                System.Numerics.BigInteger k = PyTypes.ToBigInteger(shape);
                if (k < 1 || k > MaxErlangShape)
                {
                    detail = "Erlang shape must be a whole number from 1 to " + MaxErlangShape + ".";
                    return false;
                }

                result = Erlang((int)k);
                return true;
            }

            case "gamma":
            case "lognormal":
            case "hyperexponential":
            {
                object? raw = options == null ? null : PyTypes.Get(options, "scv");
                if (raw == null || !PyTypes.IsNumber(raw))
                {
                    detail = "A " + name + " distribution needs a numeric scv, e.g. {\"type\": \"" + name + "\", \"scv\": 2}.";
                    return false;
                }

                double scv = PyTypes.ToDouble(raw);
                try
                {
                    if (name == "gamma")
                    {
                        result = Gamma(scv);
                    }
                    else if (name == "lognormal")
                    {
                        result = LogNormal(scv);
                    }
                    else
                    {
                        result = HyperExponential(scv);
                    }
                }
                catch (ValueError error)
                {
                    detail = error.Message;
                    return false;
                }

                return true;
            }

            default:
                return false;
        }
    }

    /// <summary>
    /// Creates a sampler of times with mean 1 / <paramref name="rate"/>. The exponential and deterministic samplers
    /// consume the random stream exactly like the original generator did (so seeded results are unchanged).
    /// </summary>
    public Func<PythonRandom, double> CreateSampler(double rate)
    {
        double mean = 1.0 / rate;
        double parameter = Parameter;

        switch (Kind)
        {
            case DistributionKind.Deterministic:
                return rng => mean;
            case DistributionKind.Uniform:
                return rng => rng.NextDouble() * 2.0 * mean;
            case DistributionKind.Erlang:
            {
                int phases = (int)parameter;
                double phaseRate = phases * rate;
                return rng =>
                {
                    double total = 0.0;
                    for (int i = 0; i < phases; i++)
                    {
                        total += rng.ExpoVariate(phaseRate);
                    }

                    return total;
                };
            }

            case DistributionKind.Gamma:
            {
                double shape = 1.0 / parameter;
                double scale = mean * parameter;
                return rng => Variates.Gamma(rng, shape, scale);
            }

            case DistributionKind.LogNormal:
            {
                double sigma2 = Math.Log(1.0 + parameter);
                double sigma = Math.Sqrt(sigma2);
                double mu = Math.Log(mean) - sigma2 / 2.0;
                return rng => Math.Exp(mu + sigma * Variates.StandardNormal(rng));
            }

            case DistributionKind.HyperExponential:
            {
                // Balanced-means two-phase hyperexponential: p / rate1 = (1 - p) / rate2.
                double p = 0.5 * (1.0 + Math.Sqrt((parameter - 1.0) / (parameter + 1.0)));
                double rate1 = 2.0 * p * rate;
                double rate2 = 2.0 * (1.0 - p) * rate;
                return rng => rng.NextDouble() < p ? rng.ExpoVariate(rate1) : rng.ExpoVariate(rate2);
            }

            default:
                return rng => rng.ExpoVariate(rate);
        }
    }
}

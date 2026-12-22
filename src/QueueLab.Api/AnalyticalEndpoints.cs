using QueueLab.Core.Common;
using QueueLab.Core.Queueing;

namespace QueueLab.Api;

/// <summary>
/// The additional analytical models (POST /api/queueing/{model}) and the model catalogue (GET /api/queueing/models).
/// Every route returns the same shape as /queueing/mm1: {"status": "success", "result": {model, assumptions, input, metrics}}.
/// </summary>
internal static class AnalyticalEndpoints
{
    // ------------------------------------------------------------------ routes

    /// <summary>Finite capacity, one server (M/M/1/K).</summary>
    public static Task<IResult> Mm1K(HttpRequest request)
    {
        return Handle(request, data => new MMCKQueue(
            Number(data, "arrival_rate"),
            Number(data, "service_rate"),
            1,
            Whole(data, "capacity")).Calculate());
    }

    /// <summary>Finite capacity, c servers (M/M/c/K).</summary>
    public static Task<IResult> MmcK(HttpRequest request)
    {
        return Handle(request, data => new MMCKQueue(
            Number(data, "arrival_rate"),
            Number(data, "service_rate"),
            Whole(data, "server_count"),
            Whole(data, "capacity")).Calculate());
    }

    /// <summary>Erlang B loss system (M/M/c/c): no waiting room, so capacity equals the server count.</summary>
    public static Task<IResult> ErlangB(HttpRequest request)
    {
        return Handle(request, data =>
        {
            int servers = Whole(data, "server_count");
            return new MMCKQueue(Number(data, "arrival_rate"), Number(data, "service_rate"), servers, servers).Calculate();
        });
    }

    /// <summary>Infinite servers (M/M/inf).</summary>
    public static Task<IResult> MmInf(HttpRequest request)
    {
        return Handle(request, data => new MMInfQueue(Number(data, "arrival_rate"), Number(data, "service_rate")).Calculate());
    }

    /// <summary>Finite source / machine repair (M/M/c//N).</summary>
    public static Task<IResult> MmcN(HttpRequest request)
    {
        return Handle(request, data => new MMCNQueue(
            Number(data, "arrival_rate"),
            Number(data, "service_rate"),
            Whole(data, "server_count"),
            Whole(data, "population")).Calculate());
    }

    /// <summary>M/G/1 (exact Pollaczek-Khinchine). Service variability via service_scv, service_cv or service_variance.</summary>
    public static Task<IResult> Mg1(HttpRequest request)
    {
        return Handle(request, data =>
        {
            double lambda = Number(data, "arrival_rate");
            double mu = Number(data, "service_rate");
            return new MG1Queue(lambda, mu, Variability(data, "service", mu)).Calculate();
        });
    }

    /// <summary>M/D/1 (deterministic service).</summary>
    public static Task<IResult> Md1(HttpRequest request)
    {
        return Handle(request, data => MG1Queue.Deterministic(Number(data, "arrival_rate"), Number(data, "service_rate")).Calculate());
    }

    /// <summary>M/E_k/1 (Erlang-k service).</summary>
    public static Task<IResult> Mek1(HttpRequest request)
    {
        return Handle(request, data => MG1Queue.Erlang(
            Number(data, "arrival_rate"),
            Number(data, "service_rate"),
            Whole(data, "erlang_phases")).Calculate());
    }

    /// <summary>M/G/c (Allen-Cunneen approximation; Poisson arrivals).</summary>
    public static Task<IResult> Mgc(HttpRequest request)
    {
        return Handle(request, data =>
        {
            double lambda = Number(data, "arrival_rate");
            double mu = Number(data, "service_rate");
            return new GGCQueue(lambda, mu, Whole(data, "server_count"), 1.0, Variability(data, "service", mu)).Calculate();
        });
    }

    /// <summary>G/M/1 (exact): arrival_distribution is "exponential", "deterministic" or "erlang" (with erlang_phases).</summary>
    public static Task<IResult> Gm1(HttpRequest request)
    {
        return Handle(request, data =>
        {
            object? text = PyTypes.Get(data, "arrival_distribution");
            if (text == null)
            {
                throw new ValueError("arrival_distribution is required (exponential, deterministic or erlang).");
            }

            string? name = text as string;
            ArrivalPattern pattern;
            if (name == "exponential")
            {
                pattern = ArrivalPattern.Exponential;
            }
            else if (name == "deterministic")
            {
                pattern = ArrivalPattern.Deterministic;
            }
            else if (name == "erlang")
            {
                pattern = ArrivalPattern.Erlang;
            }
            else
            {
                throw new ValueError("Unsupported arrival distribution.");
            }

            int phases = pattern == ArrivalPattern.Erlang ? Whole(data, "erlang_phases") : 1;
            return new GM1Queue(Number(data, "arrival_rate"), Number(data, "service_rate"), pattern, phases).Calculate();
        });
    }

    /// <summary>G/G/1 (Kingman / Allen-Cunneen approximation).</summary>
    public static Task<IResult> Gg1(HttpRequest request)
    {
        return Handle(request, data =>
        {
            double lambda = Number(data, "arrival_rate");
            double mu = Number(data, "service_rate");
            return new GGCQueue(lambda, mu, 1, Variability(data, "arrival", lambda), Variability(data, "service", mu)).Calculate();
        });
    }

    /// <summary>G/G/c (Allen-Cunneen approximation).</summary>
    public static Task<IResult> Ggc(HttpRequest request)
    {
        return Handle(request, data =>
        {
            double lambda = Number(data, "arrival_rate");
            double mu = Number(data, "service_rate");
            return new GGCQueue(
                lambda,
                mu,
                Whole(data, "server_count"),
                Variability(data, "arrival", lambda),
                Variability(data, "service", mu)).Calculate();
        });
    }

    /// <summary>
    /// Priority queue (M/M/1, M/G/1, M/M/c, G/G/1, G/G/c priority). Body: server_count (default 1), discipline
    /// ("non_preemptive" or "preemptive_resume") and classes (highest priority first), each with arrival_rate,
    /// service_rate and optionally arrival_scv / service_scv (or _cv / _variance; default 1 = Poisson / exponential).
    /// </summary>
    public static Task<IResult> Priority(HttpRequest request)
    {
        return Handle(request, data =>
        {
            int servers = PyTypes.Get(data, "server_count") == null ? 1 : Whole(data, "server_count");

            object? disciplineText = PyTypes.Get(data, "discipline");
            PriorityDiscipline discipline;
            string? disciplineName = disciplineText as string;
            if (disciplineName == "non_preemptive")
            {
                discipline = PriorityDiscipline.NonPreemptive;
            }
            else if (disciplineName == "preemptive_resume")
            {
                discipline = PriorityDiscipline.PreemptiveResume;
            }
            else
            {
                throw new ValueError("discipline is required: use non_preemptive or preemptive_resume.");
            }

            List<object?>? items = PyTypes.Get(data, "classes") as List<object?>;
            if (items == null || items.Count == 0)
            {
                throw new ValueError("classes must be a non-empty list of priority classes (highest priority first).");
            }

            List<PriorityClassSpec> specs = new List<PriorityClassSpec>();
            for (int i = 0; i < items.Count; i++)
            {
                Dictionary<string, object?>? item = items[i] as Dictionary<string, object?>;
                if (item == null)
                {
                    throw new ValueError("Class " + (i + 1) + ": each priority class must be a JSON object.");
                }

                try
                {
                    double lambda = Number(item, "arrival_rate");
                    double mu = Number(item, "service_rate");
                    specs.Add(new PriorityClassSpec(
                        lambda,
                        mu,
                        OptionalVariability(item, "arrival", lambda),
                        OptionalVariability(item, "service", mu)));
                }
                catch (ValueError error)
                {
                    throw new ValueError("Class " + (i + 1) + ": " + error.Message);
                }
            }

            return new PriorityQueueModel(servers, discipline, specs).Calculate();
        });
    }

    /// <summary>Lists every analytical model with its route and required fields (handy for building a UI).</summary>
    public static IResult Models()
    {
        List<object?> models = new List<object?>
        {
            Describe("M/M/1", "mm1", true, "arrival_rate", "service_rate"),
            Describe("M/M/c", "mmc", true, "arrival_rate", "service_rate", "server_count"),
            Describe("M/M/inf", "mminf", true, "arrival_rate", "service_rate"),
            Describe("M/M/1/K", "mm1k", true, "arrival_rate", "service_rate", "capacity"),
            Describe("M/M/c/K", "mmck", true, "arrival_rate", "service_rate", "server_count", "capacity"),
            Describe("M/M/c/c (Erlang B)", "erlang-b", true, "arrival_rate", "service_rate", "server_count"),
            Describe("M/M/c//N (finite source)", "mmcn", true, "arrival_rate (per source)", "service_rate", "server_count", "population"),
            Describe("M/G/1", "mg1", true, "arrival_rate", "service_rate", "service_scv | service_cv | service_variance"),
            Describe("M/D/1", "md1", true, "arrival_rate", "service_rate"),
            Describe("M/Ek/1", "mek1", true, "arrival_rate", "service_rate", "erlang_phases"),
            Describe("G/M/1", "gm1", true, "arrival_rate", "service_rate", "arrival_distribution", "erlang_phases (if erlang)"),
            Describe("M/G/c", "mgc", false, "arrival_rate", "service_rate", "server_count", "service_scv | service_cv | service_variance"),
            Describe("G/G/1", "gg1", false, "arrival_rate", "service_rate", "arrival_scv | arrival_cv | arrival_variance", "service_scv | service_cv | service_variance"),
            Describe("Priority M/M/1, M/M/c, M/G/1, G/G/1, G/G/c (exact for M/M and M/G/1, else approx.)", "priority", false, "server_count (default 1)", "discipline: non_preemptive | preemptive_resume", "classes[] (highest priority first): arrival_rate, service_rate, optional arrival_scv, service_scv"),
            Describe("G/G/c", "ggc", false, "arrival_rate", "service_rate", "server_count", "arrival_scv | arrival_cv | arrival_variance", "service_scv | service_cv | service_variance"),
        };

        Dictionary<string, object?> body = new Dictionary<string, object?>();
        body["status"] = "success";
        body["models"] = models;
        return new JsonBodyResult(body);
    }

    // ----------------------------------------------------------------- helpers

    private static Dictionary<string, object?> Describe(string name, string path, bool exact, params string[] fields)
    {
        List<object?> required = new List<object?>();
        foreach (string field in fields)
        {
            required.Add(field);
        }

        Dictionary<string, object?> item = new Dictionary<string, object?>();
        item["model"] = name;
        item["path"] = "/api/queueing/" + path;
        item["method"] = "POST";
        item["exact"] = exact;
        item["fields"] = required;
        return item;
    }

    private static async Task<IResult> Handle(HttpRequest request, Func<Dictionary<string, object?>, QueueModelResult> build)
    {
        Dictionary<string, object?>? data = await RequestParsing.ReadJsonBody(request) as Dictionary<string, object?>;
        if (data == null)
        {
            return Errors.StatusMessage(400, "Provide a JSON request body.");
        }

        try
        {
            QueueModelResult result = build(data);

            Dictionary<string, object?> body = new Dictionary<string, object?>();
            body["status"] = "success";
            body["result"] = result.ToDict();
            return new JsonBodyResult(body);
        }
        catch (ValueError error)
        {
            return Errors.StatusMessage(400, error.Message);
        }
    }

    /// <summary>A required numeric field (numbers, bools and numeric strings are accepted, like the M/M/1 route).</summary>
    private static double Number(Dictionary<string, object?> data, string key)
    {
        object? value = PyTypes.Get(data, key);
        if (value == null)
        {
            throw new ValueError(key + " is required.");
        }

        return PyTypes.ToFloat(value);
    }

    /// <summary>A required whole number (fractions and booleans are rejected, like server_count in /queueing/mmc).</summary>
    private static int Whole(Dictionary<string, object?> data, string key)
    {
        object? value = PyTypes.Get(data, key);
        if (value == null)
        {
            throw new ValueError(key + " is required.");
        }

        if (value is bool)
        {
            throw new ValueError(key + " must be a positive integer.");
        }

        double numeric = PyTypes.ToFloat(value);
        if (!double.IsFinite(numeric) || numeric != Math.Floor(numeric))
        {
            throw new ValueError(key + " must be a positive integer.");
        }

        // Anything above the limit is rejected by the model with a clear message.
        if (numeric > QueueLimit)
        {
            return QueueLimit;
        }

        if (numeric < -QueueLimit)
        {
            return -QueueLimit;
        }

        return (int)numeric;
    }

    private const int QueueLimit = 100001;

    /// <summary>Like <see cref="Variability"/>, but returns 1 (Poisson / exponential) when none of the three keys is given.</summary>
    private static double OptionalVariability(Dictionary<string, object?> data, string prefix, double rate)
    {
        if (PyTypes.Get(data, prefix + "_scv") == null
            && PyTypes.Get(data, prefix + "_cv") == null
            && PyTypes.Get(data, prefix + "_variance") == null)
        {
            return 1.0;
        }

        return Variability(data, prefix, rate);
    }

    /// <summary>
    /// Squared coefficient of variation of a time distribution, given as <c>{prefix}_scv</c>, <c>{prefix}_cv</c>
    /// (standard deviation / mean) or <c>{prefix}_variance</c> (in time units squared). Exactly one must be present.
    /// </summary>
    private static double Variability(Dictionary<string, object?> data, string prefix, double rate)
    {
        string scvKey = prefix + "_scv";
        string cvKey = prefix + "_cv";
        string varianceKey = prefix + "_variance";

        int given = 0;
        foreach (string key in new[] { scvKey, cvKey, varianceKey })
        {
            if (PyTypes.Get(data, key) != null)
            {
                given++;
            }
        }

        if (given == 0)
        {
            throw new ValueError(scvKey + " (or " + cvKey + " / " + varianceKey + ") is required.");
        }

        if (given > 1)
        {
            throw new ValueError("Provide only one of " + scvKey + ", " + cvKey + " and " + varianceKey + ".");
        }

        object? scv = PyTypes.Get(data, scvKey);
        if (scv != null)
        {
            return PyTypes.ToFloat(scv);
        }

        object? cv = PyTypes.Get(data, cvKey);
        if (cv != null)
        {
            double value = PyTypes.ToFloat(cv);
            if (value < 0)
            {
                throw new ValueError(cvKey + " must be zero or greater.");
            }

            return value * value;
        }

        double variance = PyTypes.ToFloat(PyTypes.Get(data, varianceKey));
        if (variance < 0)
        {
            throw new ValueError(varianceKey + " must be zero or greater.");
        }

        // SCV = variance / mean², and the mean is 1 / rate.
        return variance * rate * rate;
    }
}

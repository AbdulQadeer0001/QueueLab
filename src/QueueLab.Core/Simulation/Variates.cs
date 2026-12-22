using QueueLab.Core.Common;

namespace QueueLab.Core.Simulation;

/// <summary>
/// Random variates built on <see cref="PythonRandom"/>'s uniform stream, following the same algorithms as CPython's
/// <c>random</c> module (so a seeded run is reproducible and matches Python when the same algorithm is used).
/// </summary>
public static class Variates
{
    private static readonly double NormalMagicConstant = 4.0 * Math.Exp(-0.5) / Math.Sqrt(2.0);

    /// <summary>Standard normal variate (Kinderman–Monahan ratio method, as in <c>random.normalvariate</c>).</summary>
    public static double StandardNormal(PythonRandom rng)
    {
        while (true)
        {
            double u1 = rng.NextDouble();
            double u2 = 1.0 - rng.NextDouble();
            double z = NormalMagicConstant * (u1 - 0.5) / u2;
            double zz = z * z / 4.0;
            if (zz <= -Math.Log(u2))
            {
                return z;
            }
        }
    }

    /// <summary>Gamma variate with the given shape and scale (mean = shape · scale), Marsaglia–Tsang method.</summary>
    public static double Gamma(PythonRandom rng, double shape, double scale)
    {
        if (shape < 1.0)
        {
            // Boost: Gamma(a) = Gamma(a + 1) · U^(1/a)
            double boost = rng.NextDouble();
            return Gamma(rng, shape + 1.0, scale) * Math.Pow(boost, 1.0 / shape);
        }

        double d = shape - 1.0 / 3.0;
        double c = 1.0 / Math.Sqrt(9.0 * d);
        while (true)
        {
            double x;
            double v;
            do
            {
                x = StandardNormal(rng);
                v = 1.0 + c * x;
            }
            while (v <= 0.0);

            v = v * v * v;
            double u = rng.NextDouble();
            if (u < 1.0 - 0.0331 * x * x * x * x)
            {
                return d * v * scale;
            }

            if (Math.Log(u) < 0.5 * x * x + d * (1.0 - v + Math.Log(v)))
            {
                return d * v * scale;
            }
        }
    }
}

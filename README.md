# QueueLab for .NET

A C# port of the QueueLab queueing-simulation backend (originally Python / Flask), with

* **`QueueLab.Api`** – an ASP.NET Core API with the **same routes and JSON** as the Flask app, so your existing React UI connects without changes.
* **`QueueLab.Desktop`** – a native desktop GUI (Avalonia, Windows / Linux / macOS) that looks and works like the web UI.
* **`QueueLab.Core`** – the engine both of them use (simulation, statistics, import/export).
* **`QueueLab.Tests`** – xUnit tests, including 145 requests whose expected answers were recorded from your real Python backend.

## Requirements

.NET SDK 8.0 or newer (<https://dotnet.microsoft.com/download>). Nothing else.

## Run

```bash
# 1. API for the React UI (listens on http://127.0.0.1:5000, exactly like `flask run`)
dotnet run --project src/QueueLab.Api

# 2. Desktop app (no server needed; it uses the engine directly)
dotnet run --project src/QueueLab.Desktop

# 3. Tests
dotnet test
```

The React UI defaults to `http://127.0.0.1:5000`, so just start the API and open the UI. To use another address
or port: `dotnet run --project src/QueueLab.Api --urls http://0.0.0.0:8000`, then set the same address in the UI's
connection setting (bottom of its sidebar).

## API

Identical to the Flask version (same paths, methods, request fields, response fields and error messages):

| Method | Path |
| --- | --- |
| GET | `/api/health` |
| GET | `/api/dataset/nadra` |
| GET | `/api/simulation/single-server/nadra` |
| GET | `/api/simulation/multi-server/nadra/{servers}` |
| POST | `/api/queueing/mm1`, `/api/queueing/mmc` |
| GET | `/api/queueing/models` (catalogue of every analytical model and its fields) |
| POST | `/api/queueing/mminf`, `mm1k`, `mmck`, `erlang-b`, `mmcn`, `mg1`, `md1`, `mek1`, `mgc`, `gm1`, `gg1`, `ggc`, `priority` (see below) |
| POST | `/api/simulation/run`, `/generate-and-run`, `/upload-and-run`, `/replicate`, `/compare` |
| POST | `/api/simulation/export/csv`, `/export/excel`, `/run-and-export/csv`, `/run-and-export/excel` |
| POST | `/api/statistics/describe-upload` |

CORS allows any origin (like `flask-cors` did) and uploads are limited to 50 MB.

## Does it give the same numbers as the Python version?

Yes, on purpose. A few things had to be ported very carefully for that:

| Python behaviour | How it is reproduced |
| --- | --- |
| `random.Random(seed)` | Bit-exact port of CPython's Mersenne Twister, seeding, `random()` and `expovariate()`. The same seed gives the same customers. |
| `round(x, n)` | Exact decimal rounding of the binary value with ties-to-even (`round(0.125, 2) == 0.12`); C#'s `Math.Round` differs. |
| `sum()` (3.12+), `np.mean` | Compensated summation and NumPy's pairwise summation. |
| `scipy.stats.t.ppf` | Student-t quantile from MathNet.Numerics. |
| `pandas.read_csv / read_excel` | Missing-value tokens, dtype inference, duplicate-header renaming, and the way `iterrows()` turns ids like `1` into `1.0` in mixed sheets. |
| `csv.DictWriter`, `str(dict)`, `repr(float)` | CRLF, minimal quoting, `{'1': 0.5}`, `1e-05`, `100.0`. |
| `isinstance(x, int)` validation | JSON numbers keep their int / float / bool distinction, so `3.0` is rejected as a customer count just like before. |

### Intentional differences

* Safety limits that Python did not have: at most 1,000,000 customers per run, 100,000 servers, and 50,000,000 customers in total for replications.
* A JSON body containing the literal `NaN` / `Infinity` is rejected as invalid JSON (Python accepted it and then rejected the value).
* Unexpected server errors return JSON `{"status":"error","message":...}` with status 500 instead of an HTML page.
* `SimPy` was listed in `requirements.txt` but never used, so nothing replaces it.
* The date/time text columns of the NADRA workbook are not loaded; no endpoint exposes them.

## Analytical queueing models

All models return the same JSON shape as `/api/queueing/mm1`: `{"status": "success", "result": {model, assumptions, input, metrics}}`.
Rates are per time unit; times in the results are in the same unit. Errors (unstable queue, bad field) are HTTP 400 with `{"status": "error", "message": ...}`.

| Model | Route | Fields | Method |
| --- | --- | --- | --- |
| M/M/1, M/M/c | `mm1`, `mmc` | `arrival_rate`, `service_rate`, (`server_count`) | exact |
| M/M/∞ | `mminf` | `arrival_rate`, `service_rate` | exact |
| M/M/1/K | `mm1k` | `arrival_rate`, `service_rate`, `capacity` | exact |
| M/M/c/K | `mmck` | `arrival_rate`, `service_rate`, `server_count`, `capacity` | exact |
| M/M/c/c (Erlang B) | `erlang-b` | `arrival_rate`, `service_rate`, `server_count` | exact |
| M/M/c//N (finite source) | `mmcn` | `arrival_rate` (per source), `service_rate`, `server_count`, `population` | exact |
| M/G/1 | `mg1` | `arrival_rate`, `service_rate`, one of `service_scv` / `service_cv` / `service_variance` | exact (Pollaczek–Khinchine) |
| M/D/1 | `md1` | `arrival_rate`, `service_rate` | exact |
| M/Ek/1 | `mek1` | `arrival_rate`, `service_rate`, `erlang_phases` | exact |
| G/M/1 | `gm1` | `arrival_rate`, `service_rate`, `arrival_distribution` (`exponential`, `deterministic`, `erlang`), `erlang_phases` | exact |
| M/G/c | `mgc` | `arrival_rate`, `service_rate`, `server_count`, service variability | approximation (Allen–Cunneen) |
| G/G/1 | `gg1` | `arrival_rate`, `service_rate`, arrival and service variability | approximation (Kingman) |
| G/G/c | `ggc` | `arrival_rate`, `service_rate`, `server_count`, arrival and service variability | approximation (Allen–Cunneen) |

**Variability** is given as the squared coefficient of variation (`*_scv`: 1 = exponential, 0 = deterministic, 1/k = Erlang-k),
or as the coefficient of variation (`*_cv`), or as the variance of the time itself (`*_variance`). Give exactly one per distribution.
`service_rate` is always 1 / mean service time and `arrival_rate` is 1 / mean inter-arrival time.

Example:

```bash
curl -X POST http://127.0.0.1:5000/api/queueing/ggc -H "Content-Type: application/json" \
  -d '{"arrival_rate": 4, "service_rate": 5, "server_count": 2, "arrival_scv": 2, "service_scv": 0.5}'
```

Notes: the finite-capacity and finite-source models are stable for any load; the others require λ < c·μ. The G/G/c and M/G/c
formulas are well-known approximations (exact for M/M/c and M/G/1) — compare them against the simulator for your own data.
The desktop **Queueing Theory** page offers all of these models.

## Simulation distributions (G/G/1 and G/G/c)

`arrival_distribution` and `service_distribution` (in `/simulation/generate-and-run`, `/simulation/replicate`, `/simulation/compare` and the exports)
accept either a plain string or an object with one parameter. The mean is always `1 / rate`, so the rate fields keep their meaning.

| Distribution | Value | Variability (SCV) |
| --- | --- | --- |
| Exponential | `"exponential"` | 1 |
| Deterministic | `"deterministic"` | 0 |
| Uniform on 0 … 2/rate | `"uniform"` | 1/3 |
| Erlang-k | `{"type": "erlang", "shape": 3}` | 1/k |
| Gamma | `{"type": "gamma", "scv": 0.5}` | any value above 0 |
| Lognormal | `{"type": "lognormal", "scv": 2}` | any value above 0 |
| Hyperexponential (balanced two-phase) | `{"type": "hyperexponential", "scv": 4}` | 1 or more |

```bash
curl -X POST http://127.0.0.1:5000/api/simulation/generate-and-run -H "Content-Type: application/json" \
  -d '{"simulation_type": "multi_server", "server_count": 2, "customer_count": 5000, "arrival_rate": 1.5, "service_rate": 1,
       "arrival_distribution": {"type": "erlang", "shape": 2}, "service_distribution": {"type": "lognormal", "scv": 2}, "seed": 42}'
```

Use the same SCV values in `/api/queueing/ggc` to compare the simulation against the Allen–Cunneen approximation.
Seeded runs are reproducible. Exponential and deterministic streams are unchanged from the original Python-compatible generator;
the other distributions use CPython's own algorithms (Kinderman–Monahan normal, Marsaglia–Tsang gamma) on the same Mersenne Twister.
One intentional difference from the Python backend: the error for an unknown `arrival_distribution` in the shared run helper now lists all supported names.
The desktop Simulator and Replications pages have a distribution picker for each side.

## Priority queues

`POST /api/queueing/priority` solves a priority queue with one or c servers and K priority classes (first class in the list = highest priority;
FCFS inside a class). Both disciplines are supported: `non_preemptive` and `preemptive_resume`.

```bash
curl -X POST http://127.0.0.1:5000/api/queueing/priority -H "Content-Type: application/json" \
  -d '{"server_count": 2, "discipline": "non_preemptive",
       "classes": [{"arrival_rate": 1, "service_rate": 2},
                   {"arrival_rate": 1, "service_rate": 2},
                   {"arrival_rate": 0.8, "service_rate": 2, "service_scv": 0.5}]}'
```

Per class you give `arrival_rate`, `service_rate` and optionally `arrival_scv` / `service_scv` (or `_cv` / `_variance`; default 1 = Poisson / exponential).
The response has the usual `metrics` (arrival-weighted averages over all classes) plus a `classes` array with the waiting time, system time and queue lengths of each class.
`average_waiting_time` is time not in service, so for preemptive-resume it includes the time spent interrupted.

| Case | Name | Method |
| --- | --- | --- |
| 1 server, Poisson arrivals, any service times (each class may differ) | M/M/1 or M/G/1 priority | exact (Cobham; preemptive-resume formulas) |
| c servers, Poisson arrivals, exponential service, one common service rate | M/M/c priority | exact |
| anything else (non-Poisson arrivals, or c servers with general or unequal service) | G/G/1 or G/G/c priority | approximation (Allen–Cunneen on the aggregate of the classes) |

The desktop **Queueing Theory** page has a "Priority queue" option (one class per line). Priority queues are analytical only; the simulator is still FCFS.

## Hosting

Vercel (which hosted the Python version) cannot run .NET. Use the included Dockerfile on any container host
(Azure Container Apps, Fly.io, Railway, Render, ...):

```bash
docker build -t queuelab-api -f src/QueueLab.Api/Dockerfile .
docker run -p 5000:8080 queuelab-api
```

Then set that URL in the web UI.

## Desktop app

Pages match the web UI: Dashboard, Single-Server, Multi-Server, Datasets (upload CSV/XLSX/XLS, describe or simulate,
built-in NADRA data), Compare, Replications and Queueing Theory. Charts are drawn with plain Avalonia drawing code,
so there are no chart-library dependencies. Exports (CSV / Excel) use the native save dialog.
#   Q u e u e L a b  
 
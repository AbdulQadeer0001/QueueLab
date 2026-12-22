# QueueLab

**A queue simulation studio written in C#.** Simulate waiting lines, calculate classic queueing models, and compare what-if scenarios, either in a desktop app or through a REST API.

Think of a service counter: customers arrive, wait in line, get served and leave. QueueLab helps you answer questions such as *"How long will people wait?"* and *"What changes if we add a second server?"*

## Features

- **Simulation:** single-server, multi-server (shared FCFS line) and priority queues
- **Queueing theory:** calculators for Markovian, general-service, finite-capacity and priority models
- **Flexible distributions:** exponential, deterministic, uniform, Erlang, gamma, lognormal and hyperexponential
- **Replications:** repeated runs with confidence intervals
- **Scenario comparison:** up to 20 configurations side by side
- **Your own data:** upload CSV, XLSX or XLS files
- **Observed data:** replay the bundled NADRA dataset
- **Export:** CSV and Excel

## Architecture

```mermaid
flowchart LR
    D[QueueLab.Desktop<br/>Avalonia app] --> C[QueueLab.Core<br/>simulation engine]
    A[QueueLab.Api<br/>ASP.NET Core] --> C
    T[QueueLab.Tests<br/>xUnit] --> C
    T --> A
```

The desktop app uses the engine directly, so it works offline and does not need the API to be running.

| Path | Contents |
|---|---|
| `src/QueueLab.Core` | Simulation, analytical models, statistics, file loading and export |
| `src/QueueLab.Api` | REST API, Dockerfile and observed data |
| `src/QueueLab.Desktop` | Cross-platform desktop UI |
| `tests/QueueLab.Tests` | Unit and golden (reference output) tests |
| `tools/verification` | Python scripts used to check the C# port |

QueueLab is a C# port of an earlier Python/Flask backend. The golden tests compare the C# results with outputs recorded from that original.

## Getting started

### Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download) or newer
- Docker (optional, for running the API in a container)

### Clone and build

```bash
git clone https://github.com/AbdulQadeer0001/QueueLab.git
cd QueueLab
dotnet build
```

### Run the desktop app

```bash
dotnet run --project src/QueueLab.Desktop
```

### Run the API

```bash
dotnet run --project src/QueueLab.Api
```

The API listens on `http://127.0.0.1:5000` unless you set another address with `--urls` or `ASPNETCORE_URLS`. Check it with:

```bash
curl http://127.0.0.1:5000/api/health
```

### Run with Docker

```bash
docker build -t queuelab-api -f src/QueueLab.Api/Dockerfile .
docker run -p 5000:8080 queuelab-api
```

## Using the desktop app

| Page | What you can do |
|---|---|
| Dashboard | See a summary of the NADRA data and jump to other pages |
| Single-Server | Simulate one server with chosen arrival and service processes |
| Multi-Server | Simulate several servers sharing one line |
| Priority Queue | Compare priority service with first-come, first-served |
| Datasets | Upload a file, view statistics and simulate it |
| Compare | Run scenarios side by side and export the results |
| Replications | Estimate metrics with confidence intervals |
| Queueing Theory | Calculate analytical models |

The sidebar switches the time unit between minutes and hours.

## API

All routes start with `/api`. The API works in **minutes**, so rates are per minute.

### Examples

These use Bash quoting.

**Calculate an M/M/1 model**

```bash
curl -X POST http://127.0.0.1:5000/api/queueing/mm1 \
  -H "Content-Type: application/json" \
  -d '{"arrival_rate": 0.5, "service_rate": 1.0}'
```

**Generate customers and simulate three servers**

```bash
curl -X POST http://127.0.0.1:5000/api/simulation/generate-and-run \
  -H "Content-Type: application/json" \
  -d '{
        "simulation_type": "multi_server",
        "server_count": 3,
        "customer_count": 100,
        "arrival_rate": 0.5,
        "service_rate": 0.3,
        "seed": 42
      }'
```

**Upload a file**

```bash
curl -X POST http://127.0.0.1:5000/api/simulation/upload-and-run \
  -F "file=@customers.csv" \
  -F "simulation_type=single_server"
```

### Endpoints

| Method | Route | Purpose |
|---|---|---|
| GET | `/health` | Service status |
| GET | `/dataset/nadra` | Observed NADRA data |
| GET | `/simulation/single-server/nadra` | Replay it with one server |
| GET | `/simulation/multi-server/nadra/{serverCount}` | Replay it with several servers |
| GET | `/queueing/models` | List of analytical models |
| POST | `/queueing/{model}` | Calculate a model (see below) |
| POST | `/simulation/run` | Simulate customers you supply as JSON |
| POST | `/simulation/generate-and-run` | Generate customers, then simulate |
| POST | `/simulation/upload-and-run` | Simulate an uploaded file |
| POST | `/statistics/describe-upload` | Descriptive statistics for a file |
| POST | `/simulation/replicate` | Replications with confidence intervals |
| POST | `/simulation/compare` | Compare scenarios |
| POST | `/simulation/export/{csv\|excel}` | Export rows you supply |
| POST | `/simulation/run-and-export/{csv\|excel}` | Simulate and export |

**Values for `{model}`:** `mm1`, `mmc`, `mminf`, `mm1k`, `mmck`, `erlang-b`, `mmcn`, `mg1`, `md1`, `mek1`, `mgc`, `gm1`, `gg1`, `ggc`, `priority`

### Distributions

Give a distribution as a name or, when it needs a parameter, as an object. The mean is always `1 / rate`.

| Distribution | Example value |
|---|---|
| Exponential | `"exponential"` |
| Deterministic | `"deterministic"` |
| Uniform | `"uniform"` |
| Erlang | `{"type": "erlang", "shape": 3}` |
| Gamma | `{"type": "gamma", "scv": 0.5}` |
| Lognormal | `{"type": "lognormal", "scv": 2}` |
| Hyperexponential | `{"type": "hyperexponential", "scv": 4}` |

`scv` is the squared coefficient of variation, a measure of how spread out the times are. Hyperexponential needs `scv` of at least 1.

## Input file format

| Column | Required | Rule |
|---|---|---|
| `arrival_time` | Yes | Number, zero or greater |
| `service_time` | Yes | Number, greater than zero |
| `customer_id` | No | Generated if missing |

```csv
customer_id,arrival_time,service_time
C1,0,4.5
C2,2,3
C3,5,6.25
```

A file can hold up to 100,000 customers, and an API request can be up to 50 MB.

## Testing

```bash
dotnet test
```

## A note on deployment

The API allows requests from any origin and has no authentication. Add access controls before exposing it publicly.# QueueLab

**A queue simulation studio written in C#.** Simulate waiting lines, calculate classic queueing models, and compare what-if scenarios, either in a desktop app or through a REST API.

Think of a service counter: customers arrive, wait in line, get served and leave. QueueLab helps you answer questions such as *"How long will people wait?"* and *"What changes if we add a second server?"*

## Features

- **Simulation:** single-server, multi-server (shared FCFS line) and priority queues
- **Queueing theory:** calculators for Markovian, general-service, finite-capacity and priority models
- **Flexible distributions:** exponential, deterministic, uniform, Erlang, gamma, lognormal and hyperexponential
- **Replications:** repeated runs with confidence intervals
- **Scenario comparison:** up to 20 configurations side by side
- **Your own data:** upload CSV, XLSX or XLS files
- **Observed data:** replay the bundled NADRA dataset
- **Export:** CSV and Excel

## Architecture

```mermaid
flowchart LR
    D[QueueLab.Desktop<br/>Avalonia app] --> C[QueueLab.Core<br/>simulation engine]
    A[QueueLab.Api<br/>ASP.NET Core] --> C
    T[QueueLab.Tests<br/>xUnit] --> C
    T --> A
```

The desktop app uses the engine directly, so it works offline and does not need the API to be running.

| Path | Contents |
|---|---|
| `src/QueueLab.Core` | Simulation, analytical models, statistics, file loading and export |
| `src/QueueLab.Api` | REST API, Dockerfile and observed data |
| `src/QueueLab.Desktop` | Cross-platform desktop UI |
| `tests/QueueLab.Tests` | Unit and golden (reference output) tests |
| `tools/verification` | Python scripts used to check the C# port |

QueueLab is a C# port of an earlier Python/Flask backend. The golden tests compare the C# results with outputs recorded from that original.

## Getting started

### Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download) or newer
- Docker (optional, for running the API in a container)

### Clone and build

```bash
git clone https://github.com/AbdulQadeer0001/QueueLab.git
cd QueueLab
dotnet build
```

### Run the desktop app

```bash
dotnet run --project src/QueueLab.Desktop
```

### Run the API

```bash
dotnet run --project src/QueueLab.Api
```

The API listens on `http://127.0.0.1:5000` unless you set another address with `--urls` or `ASPNETCORE_URLS`. Check it with:

```bash
curl http://127.0.0.1:5000/api/health
```

### Run with Docker

```bash
docker build -t queuelab-api -f src/QueueLab.Api/Dockerfile .
docker run -p 5000:8080 queuelab-api
```

## Using the desktop app

| Page | What you can do |
|---|---|
| Dashboard | See a summary of the NADRA data and jump to other pages |
| Single-Server | Simulate one server with chosen arrival and service processes |
| Multi-Server | Simulate several servers sharing one line |
| Priority Queue | Compare priority service with first-come, first-served |
| Datasets | Upload a file, view statistics and simulate it |
| Compare | Run scenarios side by side and export the results |
| Replications | Estimate metrics with confidence intervals |
| Queueing Theory | Calculate analytical models |

The sidebar switches the time unit between minutes and hours.

## API

All routes start with `/api`. The API works in **minutes**, so rates are per minute.

### Examples

These use Bash quoting.

**Calculate an M/M/1 model**

```bash
curl -X POST http://127.0.0.1:5000/api/queueing/mm1 \
  -H "Content-Type: application/json" \
  -d '{"arrival_rate": 0.5, "service_rate": 1.0}'
```

**Generate customers and simulate three servers**

```bash
curl -X POST http://127.0.0.1:5000/api/simulation/generate-and-run \
  -H "Content-Type: application/json" \
  -d '{
        "simulation_type": "multi_server",
        "server_count": 3,
        "customer_count": 100,
        "arrival_rate": 0.5,
        "service_rate": 0.3,
        "seed": 42
      }'
```

**Upload a file**

```bash
curl -X POST http://127.0.0.1:5000/api/simulation/upload-and-run \
  -F "file=@customers.csv" \
  -F "simulation_type=single_server"
```

### Endpoints

| Method | Route | Purpose |
|---|---|---|
| GET | `/health` | Service status |
| GET | `/dataset/nadra` | Observed NADRA data |
| GET | `/simulation/single-server/nadra` | Replay it with one server |
| GET | `/simulation/multi-server/nadra/{serverCount}` | Replay it with several servers |
| GET | `/queueing/models` | List of analytical models |
| POST | `/queueing/{model}` | Calculate a model (see below) |
| POST | `/simulation/run` | Simulate customers you supply as JSON |
| POST | `/simulation/generate-and-run` | Generate customers, then simulate |
| POST | `/simulation/upload-and-run` | Simulate an uploaded file |
| POST | `/statistics/describe-upload` | Descriptive statistics for a file |
| POST | `/simulation/replicate` | Replications with confidence intervals |
| POST | `/simulation/compare` | Compare scenarios |
| POST | `/simulation/export/{csv\|excel}` | Export rows you supply |
| POST | `/simulation/run-and-export/{csv\|excel}` | Simulate and export |

**Values for `{model}`:** `mm1`, `mmc`, `mminf`, `mm1k`, `mmck`, `erlang-b`, `mmcn`, `mg1`, `md1`, `mek1`, `mgc`, `gm1`, `gg1`, `ggc`, `priority`

### Distributions

Give a distribution as a name or, when it needs a parameter, as an object. The mean is always `1 / rate`.

| Distribution | Example value |
|---|---|
| Exponential | `"exponential"` |
| Deterministic | `"deterministic"` |
| Uniform | `"uniform"` |
| Erlang | `{"type": "erlang", "shape": 3}` |
| Gamma | `{"type": "gamma", "scv": 0.5}` |
| Lognormal | `{"type": "lognormal", "scv": 2}` |
| Hyperexponential | `{"type": "hyperexponential", "scv": 4}` |

`scv` is the squared coefficient of variation, a measure of how spread out the times are. Hyperexponential needs `scv` of at least 1.

## Input file format

| Column | Required | Rule |
|---|---|---|
| `arrival_time` | Yes | Number, zero or greater |
| `service_time` | Yes | Number, greater than zero |
| `customer_id` | No | Generated if missing |

```csv
customer_id,arrival_time,service_time
C1,0,4.5
C2,2,3
C3,5,6.25
```

A file can hold up to 100,000 customers, and an API request can be up to 50 MB.

## Testing

```bash
dotnet test
```

## A note on deployment

The API allows requests from any origin and has no authentication. Add access controls before exposing it publicly.

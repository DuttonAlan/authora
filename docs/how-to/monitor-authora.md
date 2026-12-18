# Monitor Authora

This guide shows how to send Authora's metrics and traces to your monitoring through OpenTelemetry: Prometheus and Grafana, Jaeger, an OpenTelemetry Collector or a hosted APM. Every instrument and span is listed in [Metrics and traces](../reference/telemetry.md).

Authora exports only OTLP. It has no Prometheus scrape endpoint, so no unauthenticated metrics endpoint sits on its public listener; an OpenTelemetry Collector receives OTLP and offers Prometheus a scrape endpoint inside your network.

## 1. Turn it on

Telemetry is off by default. Turn it on and name the OTLP receiver with the standard OpenTelemetry variables:

```sh
Authora__Telemetry__Enabled=true
OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317
# Optional:
OTEL_EXPORTER_OTLP_PROTOCOL=grpc            # or http/protobuf (then usually port 4318)
OTEL_EXPORTER_OTLP_HEADERS=Authorization=Bearer%20…   # for a hosted backend
OTEL_RESOURCE_ATTRIBUTES=deployment.environment.name=production
```

Authora exports metrics and every trace. Drop what you do not need, or keep only a share of the traces, in the Collector. The logs stay on the console.

The service name is `authora` unless `OTEL_SERVICE_NAME` sets another; each process gets a random `service.instance.id`, so the instances of a [deployment with several instances](run-several-instances.md) are told apart. All settings are in the [configuration reference](../reference/configuration.md#metrics-and-traces).

Every request starts a new trace, whatever `traceparent` header it brings, so outside callers cannot choose trace Ids or force sampling.

## 2. Run a Collector

A Collector that offers the metrics to Prometheus and sends the traces to Jaeger, as in [`examples/telemetry/otel-collector.yaml`](../../examples/telemetry/otel-collector.yaml):

```yaml
receivers:
  otlp:
    protocols:
      grpc:
        endpoint: 0.0.0.0:4317
      http:
        endpoint: 0.0.0.0:4318

processors:
  batch: {}

exporters:
  prometheus:
    endpoint: 0.0.0.0:8889     # scraped by Prometheus; keep it inside your network
  otlp/jaeger:
    endpoint: jaeger:4317
    tls:
      insecure: true

service:
  pipelines:
    metrics:
      receivers: [otlp]
      processors: [batch]
      exporters: [prometheus]
    traces:
      receivers: [otlp]
      processors: [batch]
      exporters: [otlp/jaeger]
```

Use the `contrib` distribution of the Collector (`otel/opentelemetry-collector-contrib`), which contains the Prometheus exporter. Let Prometheus scrape the Collector with `honor_labels: true`, so `job` and `instance` stay the service name and the instance of Authora ([`examples/telemetry/prometheus.yml`](../../examples/telemetry/prometheus.yml)).

In Prometheus, the names have underscores, counters end in `_total` and durations in their unit, e.g. `authora_sign_ins_total`, `authora_audit_unsealed_events` and `http_server_request_duration_seconds`.

### Try it locally

The `docker-compose.yml` of the repository builds Authora from the source and has a `telemetry` profile with a Collector, Prometheus and Jaeger. It uses the same ports as the [Getting started](../tutorials/getting-started.md) tutorial, so stop that one first:

```sh
git clone https://github.com/DuttonAlan/Authora.git && cd Authora
cp .env.example .env    # then set the passwords in .env
AUTHORA_TELEMETRY=true docker compose --profile telemetry up --build
```

Prometheus is at <http://localhost:9090> (with the example alerts under *Alerts*), Jaeger at <http://localhost:16686> (service `authora`).

## 3. Watch these

| Question | PromQL |
|---|---|
| Sign-ins per minute by result | `sum by (result) (rate(authora_sign_ins_total[5m])) * 60` |
| Share of failed sign-ins | `sum(rate(authora_sign_ins_total{result="failed"}[5m])) / sum(rate(authora_sign_ins_total[5m]))` |
| Tokens issued per second by grant type | `sum by (grant_type) (rate(authora_tokens_issued_total{token_type="access_token"}[5m]))` |
| OAuth errors by endpoint and code | `sum by (endpoint, error) (rate(authora_token_errors_total[5m]))` |
| Requests rejected by the rate limits | `sum by (policy) (rate(authora_rate_limit_rejections_total[5m]))` |
| Active Sessions | `max(authora_sessions_active)` |
| Emails waiting for delivery | `max(authora_email_pending)` |
| 95th percentile of the token endpoint's duration | `histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{http_route="oauth/token"}[5m])))` |

The gauges `authora.sessions.active`, `authora.audit.unsealed_events`, `authora.email.pending` and `authora.email.oldest_pending_age` are read from the database, so every instance reports the same value: aggregate them with `max`, not `sum`.

## 4. Alert on these

[`examples/telemetry/alerts.yml`](../../examples/telemetry/alerts.yml) contains these rules for Prometheus; adjust the thresholds to your traffic:

| Alert | Expression | Why |
|---|---|---|
| Failed sign-ins | `sum(rate(authora_sign_ins_total{result="failed"}[5m])) > 1` for 10 minutes | Password guessing or credential stuffing across many accounts. |
| Lockouts | `sum(increase(authora_lockouts_total[15m])) > 5` | Guessing against particular Users. |
| Token reuse | `sum by (kind) (increase(authora_token_reuse_detected_total[5m])) > 0` | A stolen Authorization Code or Refresh Token (its Grant was revoked). Look up the audit events `oauth.authorization-code-reused` and `oauth.refresh-token-reused`. |
| Unsealed audit backlog | `max(authora_audit_unsealed_events) > 1000` for 10 minutes | The hash chain of the audit log falls behind; see [Check the integrity of the audit log](verify-the-audit-log.md). |
| Emails not delivered | `max(authora_email_oldest_pending_age_seconds) > 300` for 2 minutes | The mail server has failed for minutes. Codes to sign in expire after 10 minutes, so with sign-in by email, nobody can sign in. Check log event 14004. |

Keep alerting on the [log events worth alerting on](../reference/log-events.md#events-worth-alerting-on) as well: the logs cover events, such as a signing key that cannot be decrypted, that have no metric.

## What is not sent

No User Ids, Emails, IP addresses, Client Secrets, codes or tokens appear in metric tags or span attributes; the spans of requests carry the route template, not the path or the query string. Details are in [Metrics and traces](../reference/telemetry.md#what-is-never-recorded).

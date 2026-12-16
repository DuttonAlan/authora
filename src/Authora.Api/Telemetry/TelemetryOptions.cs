// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Api.Telemetry;

/// <summary>
///     Settings of the export of metrics and traces through OpenTelemetry (OTLP), bound from the section
///     <see cref="SectionName"/>.
/// </summary>
/// <remarks>
///     Where to send them, and how, is configured with the standard environment variables of OpenTelemetry, which the
///     SDK reads itself: <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>, <c>OTEL_EXPORTER_OTLP_PROTOCOL</c>,
///     <c>OTEL_EXPORTER_OTLP_HEADERS</c>, <c>OTEL_SERVICE_NAME</c> (defaults to <see cref="DefaultServiceName"/>) and
///     <c>OTEL_RESOURCE_ATTRIBUTES</c>.
/// </remarks>
public sealed class TelemetryOptions
{
    /// <summary>
    ///     The configuration section of the settings.
    /// </summary>
    public const string SectionName = "Authora:Telemetry";

    /// <summary>
    ///     The service name, unless <c>OTEL_SERVICE_NAME</c> or <c>OTEL_RESOURCE_ATTRIBUTES</c> sets another.
    /// </summary>
    public const string DefaultServiceName = "authora";

    /// <summary>
    ///     Turns on the OpenTelemetry SDK and the OTLP exporter. Defaults to <see langword="false"/>: nothing is sent
    ///     anywhere.
    /// </summary>
    public bool Enabled { get; set; }
}

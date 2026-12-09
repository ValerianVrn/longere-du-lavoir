using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Azure.Cosmos;

namespace Longere.Api.Infrastructure.Cosmos;

/// <summary>Cosmos settings: COSMOS_CONNECTION_STRING, COSMOS_DATABASE (default "longere"), COSMOS_GATEWAY_MODE (emulator).</summary>
public sealed class CosmosOptions
{
    public required string ConnectionString { get; init; }
    public string Database { get; init; } = "longere";
    /// <summary>The Linux emulator only speaks gateway mode over plain HTTP.</summary>
    public bool GatewayMode { get; init; }
    /// <summary>Shared database throughput (RU/s), used only when the database is created. Free tier: 1000 RU/s for the account.</summary>
    public int DatabaseThroughput { get; init; } = 400;
}

/// <summary>Writes every date as "2026-12-20T18:30:00Z" so string comparisons in queries follow time order.</summary>
public sealed class UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        DateTimeOffset.Parse(reader.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(ToText(value));

    public static string ToText(DateTimeOffset value) => value.ToUniversalTime().ToString(Format, CultureInfo.InvariantCulture);
}

/// <summary>Creates the client, the database and the two containers (partition key /tenantId, TTL on) once.</summary>
public sealed class CosmosSetup : IDisposable
{
    public const string BookingsContainer = "bookings";
    public const string LocksContainer = "locks";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new UtcDateTimeOffsetConverter() },
    };

    private readonly CosmosClient client;
    private readonly CosmosOptions options;
    private readonly Lazy<Task<(Container Bookings, Container Locks)>> containers;

    /// <summary>The Cosmos SDK loads Newtonsoft.Json when the client starts, whatever the serializer (ADR 0002).</summary>
    public static bool SdkDependenciesPresent =>
        Type.GetType("Newtonsoft.Json.JsonConvert, Newtonsoft.Json", throwOnError: false) is not null;

    public CosmosSetup(CosmosOptions options)
    {
        if (!SdkDependenciesPresent)
        {
            throw new InvalidOperationException(
                "COSMOS_CONNECTION_STRING is set but Newtonsoft.Json, required by the Cosmos SDK at runtime, is missing. It comes with Stripe.net (ADR 0002: docs/adr/0002-cosmos-newtonsoft.md). Remove the setting to use the in-memory store.");
        }

        this.options = options;
        var clientOptions = new CosmosClientOptions
        {
            UseSystemTextJsonSerializerWithOptions = Json,
            ApplicationName = "longere-du-lavoir",
        };
        if (options.GatewayMode)
        {
            clientOptions.ConnectionMode = ConnectionMode.Gateway;
            clientOptions.LimitToEndpoint = true;
        }

        client = new CosmosClient(options.ConnectionString, clientOptions);
        containers = new Lazy<Task<(Container, Container)>>(CreateAsync);
    }

    public Task<(Container Bookings, Container Locks)> ContainersAsync() => containers.Value;

    private async Task<(Container, Container)> CreateAsync()
    {
        Database database;
        try
        {
            database = (await client.CreateDatabaseIfNotExistsAsync(options.Database, options.DatabaseThroughput)).Database;
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            // Serverless accounts refuse provisioned throughput.
            database = (await client.CreateDatabaseIfNotExistsAsync(options.Database)).Database;
        }

        var bookings = await database.CreateContainerIfNotExistsAsync(
            new ContainerProperties(BookingsContainer, "/tenantId") { DefaultTimeToLive = -1 });
        var locks = await database.CreateContainerIfNotExistsAsync(
            new ContainerProperties(LocksContainer, "/tenantId") { DefaultTimeToLive = -1 });
        return (bookings.Container, locks.Container);
    }

    public void Dispose() => client.Dispose();
}

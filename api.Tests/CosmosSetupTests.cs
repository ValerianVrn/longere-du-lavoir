using Longere.Api.Infrastructure.Cosmos;

namespace Longere.Api.Tests;

public class CosmosSetupTests
{
    [Fact]
    public void Refuses_to_start_with_a_clear_message_while_the_sdk_dependency_is_missing()
    {
        if (CosmosSetup.SdkDependenciesPresent)
        {
            return; // Decision taken (ADR 0002): CosmosIntegrationTests cover the real client.
        }

        var ex = Assert.Throws<InvalidOperationException>(() => new CosmosSetup(new CosmosOptions { ConnectionString = "AccountEndpoint=http://localhost:8081/;AccountKey=a2V5;" }));
        Assert.Contains("ADR 0002", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Dates_are_stored_as_sortable_utc_strings()
    {
        var plusTwo = new DateTimeOffset(2027, 3, 28, 19, 30, 0, TimeSpan.FromHours(2));
        Assert.Equal("2027-03-28T17:30:00Z", UtcDateTimeOffsetConverter.ToText(plusTwo));
    }
}

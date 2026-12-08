using Longere.Api.Functions;
using Longere.Api.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Longere.Api.Tests;

public class HealthFunctionTests
{
    [Fact]
    public void Returns_ok_with_configured_tenant()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.Id.Returns("demo");

        var result = new HealthFunction(tenant).Run(new DefaultHttpContext().Request);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(new HealthResponse("ok", "demo"), ok.Value);
    }
}

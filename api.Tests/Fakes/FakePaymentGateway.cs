using Longere.Api.Services.Payments;

namespace Longere.Api.Tests.Fakes;

public sealed class FakePaymentGateway : IPaymentGateway
{
    public List<CheckoutRequest> Requests { get; } = [];
    public bool Fail { get; set; }

    public Task<CheckoutSession> CreateCheckoutAsync(CheckoutRequest request, CancellationToken ct)
    {
        if (Fail)
        {
            throw new HttpRequestException("Stripe is down");
        }

        Requests.Add(request);
        var id = $"cs_test_{Requests.Count}";
        return Task.FromResult(new CheckoutSession(id, $"https://checkout.stripe.test/{id}"));
    }
}

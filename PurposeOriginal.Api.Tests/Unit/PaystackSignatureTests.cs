using PurposeOriginal.Api.Infrastructure.Payments;

namespace PurposeOriginal.Api.Tests.Unit;

public class PaystackSignatureTests
{
    private const string SecretKey = "sk_test_unit";
    private const string SigningSecret = "whsec_unit";
    private static readonly DateTimeOffset Now = new(2027, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Body = """{"event":"charge.success","data":{"reference":"PO-1"}}"""u8.ToArray();

    private static bool Check(string? header, string? legacy) =>
        PaystackSignature.IsValid(Body, header, legacy, SigningSecret, SecretKey, Now);

    [Fact]
    public void The_legacy_header_is_an_hmac_of_the_body_with_the_secret_key()
    {
        Assert.True(Check(null, PaystackSignature.Sign(Body, SecretKey)));
        Assert.True(Check(null, PaystackSignature.Sign(Body, SecretKey).ToUpperInvariant()));
        Assert.False(Check(null, PaystackSignature.Sign(Body, "sk_test_other")));
        Assert.False(Check(null, "abc"));
        Assert.False(Check(null, null));
    }

    [Fact]
    public void The_timestamped_header_must_be_recent_and_signed_with_the_signing_secret()
    {
        Assert.True(Check(PaystackSignature.SignTimestamped(Body, SigningSecret, Now.AddMinutes(-4)), null));
        Assert.False(Check(PaystackSignature.SignTimestamped(Body, SigningSecret, Now.AddMinutes(-6)), null));
        Assert.False(Check(PaystackSignature.SignTimestamped(Body, SigningSecret, Now.AddMinutes(6)), null));
        Assert.False(Check(PaystackSignature.SignTimestamped(Body, "whsec_other", Now), null));
        Assert.False(Check($"t={Now.ToUnixTimeSeconds()}", null));
    }

    [Fact]
    public void Any_listed_signature_can_match_during_a_secret_rotation()
    {
        var good = PaystackSignature.SignTimestamped(Body, SigningSecret, Now, "whk_new");
        var stale = PaystackSignature.SignTimestamped(Body, "whsec_old", Now, "whk_old");
        var t = good.Split(',')[0];

        Assert.True(Check($"{t},{stale.Split(',')[1]},{good.Split(',')[1]}", null));
    }

    [Fact]
    public void A_bad_new_header_still_falls_back_to_a_good_legacy_one()
    {
        Assert.True(Check("t=1,v1=whk:00", PaystackSignature.Sign(Body, SecretKey)));
    }
}

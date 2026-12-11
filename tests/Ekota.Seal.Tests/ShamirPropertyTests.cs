using Ekota.Seal;

namespace Ekota.Seal.Tests;

// OWNER: Teammate 1. Implement properties 1-6 from the Seal spec. These start skipped so the
// solution builds and the CI stays green until the primitives exist.
public class ShamirPropertyTests
{
    [Fact]
    public void FieldPrimeIsMersenne521() =>
        Assert.Equal(System.Numerics.BigInteger.Pow(2, 521) - 1, PrimeField.P);

    [Fact(Skip = "TODO(seal): property 1 - any k of n shares reconstruct the secret")]
    public void AnyKSharesReconstruct() { }

    [Fact(Skip = "TODO(seal): property 2 - k-1 shares fail to open")]
    public void KMinusOneSharesFail() { }

    [Fact(Skip = "TODO(seal): property 3 - duplicate reporter does not raise the count")]
    public void DuplicateReporterIsIgnored() { }

    [Fact(Skip = "TODO(seal): property 4 - same reporter, different buckets -> unrelated x")]
    public void ReporterXIsBucketSpecific() { }

    [Fact(Skip = "TODO(seal): property 5 - DB dump below threshold has no plaintext marker")]
    public void NoPlaintextBelowThreshold() { }

    [Fact(Skip = "TODO(seal): property 6 - tampered ciphertext fails to decrypt")]
    public void TamperedCiphertextFails() { }
}

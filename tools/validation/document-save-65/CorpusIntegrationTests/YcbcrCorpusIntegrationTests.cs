public sealed partial class YcbcrMetadataTests
{
 [Fact]
 [Trait("Category", "C65CorpusIntegration")]
 public void ActualPinnedJpegSubsetRetainsCompressedBytesAndIndependentConsumerPixels()
 {
  string? source=Environment.GetEnvironmentVariable("DOCVIEW_C65_YCBCR_FIXTURE");
  Assert.True(!string.IsNullOrWhiteSpace(source) && Path.IsPathFullyQualified(source),
   "Explicit absolute DOCVIEW_C65_YCBCR_FIXTURE is required; use Run-TiffRegressions.ps1 -Suite CorpusIntegration -CorpusFixturePath <path>.");
  Assert.True(File.Exists(source), "The required private corpus fixture is absent. This integration test must fail rather than silently pass or skip.");
  Assert.InRange(new FileInfo(source!).Length,1L,64L*1024*1024);
  Assert.Equal("6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA",Hash(source!));
  VerifySubset(source!,1);
 }
}

using DocView.Presentation.Core;

namespace DocView.Tests.RuntimeSettings;

public sealed class BarcodeKeySequenceTests
{
    [Fact]
    public void RequiresStartAndEnterAndEachDigitRestartsOriginalInactivityDeadline()
    {
        var clock=new Clock(); var input=new BarcodeKeySequence(clock);
        Assert.False(input.Accept('1',out _)); Assert.False(input.Accept('\r',out _));
        Assert.False(input.Accept('.',out _)); clock.Milliseconds=49; Assert.False(input.Accept('1',out _));
        clock.Milliseconds=98; Assert.False(input.Accept('2',out _)); clock.Milliseconds=147;
        Assert.True(input.Accept('\r',out int id)); Assert.Equal(12,id); Assert.False(input.Accept('\r',out _));
    }
    [Theory]
    [InlineData(".0\r")][InlineData(".2147483648\r")][InlineData(".12345678901\r")][InlineData(".12x\r")][InlineData(".\r")]
    public void IncompleteInvalidAndOverflowInputDoesNotLaunch(string keys)
    {
        var input=new BarcodeKeySequence(); foreach(char key in keys) Assert.False(input.Accept(key,out _));
    }
    [Fact]
    public void ExactDeadlineAndOwnerResetDiscardOldDigits()
    {
        var clock=new Clock(); var input=new BarcodeKeySequence(clock);
        input.Accept('.',out _); input.Accept('1',out _); clock.Milliseconds=50;
        Assert.False(input.Accept('\r',out _)); input.Accept('.',out _); input.Accept('2',out _); input.Reset();
        Assert.False(input.Accept('\r',out _));
    }
    private sealed class Clock:TimeProvider
    {internal long Milliseconds; public override long TimestampFrequency=>1000;public override long GetTimestamp()=>Milliseconds;}
}

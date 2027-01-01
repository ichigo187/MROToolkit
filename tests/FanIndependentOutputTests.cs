using System.Threading.Tasks;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class FanIndependentOutputTests
{
    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, "1", true)]
    [InlineData(true, "0", false)]
    [InlineData(true, "false", false)]
    [InlineData(true, "FALSE", false)]
    [InlineData(false, null, false)]
    [InlineData(false, "1", false)]
    public void ChoiceRequiresTongfangAndNoDisabledDeclaration(bool tongfang, string declared, bool expected)
    {
        Assert.Equal(expected, FanIndependentOutput.CanConfigure(tongfang, declared));
    }

    [Fact]
    public async Task MissingBackendCannotPersistOrWriteIndependentOutput()
    {
        Assert.False(FanIndependentOutput.Available(null));
        Assert.False(FanIndependentOutput.Enabled(null));
        Assert.False(await FanIndependentOutput.SetPreferenceAsync(null, true));
        Assert.True(await FanIndependentOutput.ApplyOnCustomEntryAsync(null));
    }
}

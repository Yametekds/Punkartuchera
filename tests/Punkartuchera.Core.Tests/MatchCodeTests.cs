using Punkartuchera.Relay.Contracts;

namespace Punkartuchera.Core.Tests;

public class MatchCodeTests
{
    [Theory]
    [InlineData("k7q2xm", "K7Q2XM")]
    [InlineData(" K7Q-2XM ", "K7Q2XM")]
    [InlineData("k7 q2 xm", "K7Q2XM")]
    public void Codes_are_forgiving_with_case_spaces_and_dashes(string input, string expected)
    {
        Assert.True(MatchCode.TryNormalize(input, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("K7Q2X")]
    [InlineData("K7Q2XMM")]
    [InlineData("K7Q2X0")]
    [InlineData("K7Q2XI")]
    [InlineData("K7Q2X%")]
    [InlineData("../../x")]
    [InlineData("K7Q2XM' or '1'='1")]
    public void Anything_that_is_not_a_code_is_rejected(string? input)
    {
        Assert.False(MatchCode.TryNormalize(input, out _));
    }

    [Fact]
    public void Generated_codes_use_only_the_alphabet_and_vary()
    {
        var codes = Enumerable.Range(0, 2000).Select(_ => MatchCode.Generate()).ToList();

        Assert.All(codes, c => Assert.True(MatchCode.TryNormalize(c, out _)));
        Assert.True(codes.Distinct().Count() > 1990);
    }
}

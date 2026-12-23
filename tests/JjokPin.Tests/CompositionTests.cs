using JjokPin.Core;
using Xunit;
using static JjokPin.Core.Composition;

public sealed class CompositionTests
{
    Answer answer;
    bool focused = true;
    int asked;
    readonly Composition composition;

    public CompositionTests() { composition = new Composition(() => { asked++; return answer; }, () => focused); }

    [Fact]
    public void MissingEndSignal_isNoticedByAsking()
    {
        composition.Start();
        answer = Answer.Typing;
        Assert.True(composition.Active);
        Assert.True(composition.Active);
        answer = Answer.None;
        Assert.False(composition.Active);
        answer = Answer.Typing;
        Assert.False(composition.Active); // 새 시작 신호가 와야 다시 켜진다
        Assert.Equal(3, asked);
    }

    [Fact]
    public void EndSignal_endsWithoutAsking()
    {
        composition.Start();
        composition.End();
        answer = Answer.Typing;
        Assert.False(composition.Active);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void NoAnswer_waitsWhileFocused_only()
    {
        composition.Start();
        answer = Answer.Unknown;
        Assert.True(composition.Active);
        focused = false;
        Assert.False(composition.Active);
    }

    [Fact]
    public void RealTyping_waitsEvenWithoutFocus()
    {
        composition.Start();
        answer = Answer.Typing;
        focused = false;
        Assert.True(composition.Active);
    }

    [Theory]
    [InlineData(2, Answer.Typing)]
    [InlineData(0, Answer.None)]
    [InlineData(-1, Answer.None)]
    [InlineData(-2, Answer.Unknown)]
    public void Length_toAnswer(int length, Answer expected) => Assert.Equal(expected, FromLength(length));
}

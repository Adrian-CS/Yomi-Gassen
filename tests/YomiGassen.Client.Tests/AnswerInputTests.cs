using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using YomiGassen.Client.Components;
using YomiGassen.Core.Game;

namespace YomiGassen.Client.Tests;

public class AnswerInputTests : BunitContext
{
    private readonly List<string> _sent = [];
    private AnswerOutcome _outcome = AnswerOutcome.Correct;

    public AnswerInputTests()
    {
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<AnswerInput> RenderInput(bool flick) => Render<AnswerInput>(p => p
        .Add(c => c.Flick, flick)
        .Add(c => c.Submit, answer =>
        {
            _sent.Add(answer);
            return Task.FromResult(_outcome);
        }));

    private static void Flick(IRenderedComponent<AnswerInput> input, string key, double dx, double dy, long finger = 1)
    {
        var button = $"button[aria-label='{key}']";
        input.Find(button).TriggerEvent("onpointerdown", new PointerEventArgs { PointerId = finger, ClientX = 100, ClientY = 100 });
        input.Find(button).TriggerEvent("onpointerup", new PointerEventArgs { PointerId = finger, ClientX = 100 + dx, ClientY = 100 + dy });
    }

    [Fact]
    public void Shows_kana_while_typing_romaji()
    {
        var input = RenderInput(flick: false);
        input.Find("input").Input("shiroutn");
        Assert.Equal("しろうtn", input.Find("output").TextContent);
        input.Find("input").Input("shirouto");
        Assert.Equal("しろうと", input.Find("output").TextContent);
        input.Find("form").Submit();
        Assert.Equal(["shirouto"], _sent);
    }

    [Fact]
    public void A_miss_clears_the_field_and_says_so()
    {
        _outcome = AnswerOutcome.Wrong;
        var input = RenderInput(flick: false);
        input.Find("input").Input("abc");
        input.Find("form").Submit();
        Assert.Equal("", input.Find("input").GetAttribute("value") ?? "");
        Assert.NotEqual("", input.Find(".hint").TextContent);
        input.Find("input").Input("a");
        Assert.Equal("", input.Find(".hint").TextContent);
    }

    [Fact]
    public void Does_not_send_an_empty_answer()
    {
        var input = RenderInput(flick: false);
        input.Find("form").Submit();
        Assert.Empty(_sent);
    }

    [Fact]
    public void Types_with_the_flick_keyboard()
    {
        var input = RenderInput(flick: true);
        Flick(input, "さ", -40, 0);
        Flick(input, "小゛゜", 0, 0);
        Flick(input, "や", 0, 40);
        Flick(input, "小゛゜", 0, 0);
        Flick(input, "あ", 0, -40);
        Assert.Equal("じょう", input.Find("output").TextContent);
        input.Find(".enter").Click();
        Assert.Equal(["じょう"], _sent);
    }

    [Fact]
    public void Follows_two_fingers_at_once()
    {
        var input = RenderInput(flick: true);
        input.Find("button[aria-label='か']").TriggerEvent("onpointerdown", new PointerEventArgs { PointerId = 1 });
        input.Find("button[aria-label='な']").TriggerEvent("onpointerdown", new PointerEventArgs { PointerId = 2 });
        input.Find("button[aria-label='か']").TriggerEvent("onpointerup", new PointerEventArgs { PointerId = 1 });
        input.Find("button[aria-label='な']").TriggerEvent("onpointerup", new PointerEventArgs { PointerId = 2 });
        Assert.Equal("かな", input.Find("output").TextContent);
    }
}

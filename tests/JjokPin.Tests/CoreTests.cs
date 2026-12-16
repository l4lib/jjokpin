using System;
using System.IO;
using System.Linq;
using JjokPin.Core;
using Xunit;

public sealed class NoteStoreTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "jjokpin-test-" + Guid.NewGuid().ToString("N"));
    NoteStore Store() => new NoteStore(root);
    static readonly DateTime Now = new DateTime(2026, 12, 16, 10, 15, 0);

    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    [Fact]
    public void SaveAndLoad_keepsKoreanTextAndLook()
    {
        var note = Store().Create(Now);
        note.Text = "장보기\r\n우유 2개";
        note.Meta.Color = 3; note.Meta.X = -500; note.Meta.Opacity = 0.7; note.Meta.TopMost = true; note.Meta.Hidden = true;
        Store().Save(note);

        var loaded = Store().LoadAll().Single();
        Assert.Equal("20261216-101500", loaded.Id);
        Assert.Equal("장보기\r\n우유 2개", loaded.Text);
        Assert.Equal(3, loaded.Meta.Color);
        Assert.Equal(-500, loaded.Meta.X);
        Assert.Equal(0.7, loaded.Meta.Opacity);
        Assert.True(loaded.Meta.TopMost && loaded.Meta.Hidden);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "notes"), "*.tmp"));
    }

    [Fact]
    public void BrokenOrPartialJson_keepsTextWithDefaults()
    {
        var a = Store().Create(Now);
        a.Text = "글은 남아야 함";
        Store().Save(a);
        var json = Path.Combine(root, "notes", a.Id + ".json");

        File.WriteAllText(json, "{ broken");
        Assert.Equal("글은 남아야 함", Store().LoadAll().Single().Text);
        Assert.Equal(1.0, Store().LoadAll().Single().Meta.Opacity);

        File.WriteAllText(json, "{\"Color\":2}");
        var meta = Store().LoadAll().Single().Meta;
        Assert.Equal(2, meta.Color);
        Assert.Equal(340, meta.Width);
        Assert.Equal(int.MinValue, meta.X);
        Assert.Equal(NoteMeta.DefaultFont, meta.FontSize);
    }

    [Fact]
    public void TextEditedInOtherEditor_getsWindowsNewlines()
    {
        var a = Store().Create(Now);
        File.WriteAllText(Path.Combine(root, "notes", a.Id + ".md"), "하나\n둘\r\n셋");
        Assert.Equal("하나\r\n둘\r\n셋", Store().LoadAll().Single().Text);
    }

    [Fact]
    public void LookOnlySave_keepsTextEditedOutside()
    {
        var store = Store();
        var note = store.Create(Now);
        note.Text = "처음 글";
        store.Save(note);
        var md = Path.Combine(root, "notes", note.Id + ".md");
        File.WriteAllText(md, "메모장에서 고친 글");

        note.Meta.Color = 2;   // 창을 옮기거나 색만 바꾼 저장
        store.Save(note);
        Assert.Equal("메모장에서 고친 글", File.ReadAllText(md));

        note.Text = "쪽핀에서 고친 글";
        store.Save(note);
        Assert.Equal("쪽핀에서 고친 글", File.ReadAllText(md));
    }

    [Fact]
    public void FailedSave_isRetriedInFull()
    {
        var store = Store();
        var note = store.Create(Now);
        var tmp = Path.Combine(root, "notes", note.Id + ".md.tmp");
        Directory.CreateDirectory(tmp); // 임시 파일 자리를 막아 저장을 실패시킨다
        note.Text = "실패해도 남아야 함";
        Assert.ThrowsAny<Exception>(() => store.Save(note));
        Directory.Delete(tmp);
        store.Save(note);
        Assert.Equal("실패해도 남아야 함", Store().LoadAll().Single().Text);
    }

    [Fact]
    public void SameSecond_andTrash_neverReuseAnId()
    {
        var a = Store().Create(Now);
        var b = Store().Create(Now);
        Assert.Equal(a.Id + "-2", b.Id);
        a.Text = "지울 글";
        Store().MoveToTrash(a);
        Assert.Equal(b.Id, Store().LoadAll().Single().Id);
        Assert.Equal("지울 글", File.ReadAllText(Path.Combine(root, "trash", a.Id + ".md")));
        Assert.Equal(a.Id + "-3", Store().Create(Now).Id);
    }

    [Fact]
    public void Settings_roundTripAndDefault()
    {
        Assert.Equal("Ctrl+Alt+N", Store().LoadSettings().Hotkey);
        Store().SaveSettings(new Settings { Hotkey = "Ctrl+Shift+F2" });
        Assert.Equal("Ctrl+Shift+F2", Store().LoadSettings().Hotkey);
    }
}

public class LogicTests
{
    [Fact]
    public void Normalize_clampsOutOfRangeValues()
    {
        var m = new NoteMeta { Color = 99, Opacity = 0.05, FontSize = 500, Width = 1, Height = 1 };
        m.Normalize(6);
        Assert.Equal(0, m.Color);
        Assert.Equal(NoteMeta.MinOpacity, m.Opacity);
        Assert.Equal(NoteMeta.MaxFont, m.FontSize);
        Assert.Equal((NoteMeta.MinWidth, NoteMeta.MinHeight), (m.Width, m.Height));
    }

    static readonly Box[] Screens = { new Box(0, 0, 1920, 1040), new Box(1920, 0, 1280, 1000) };

    [Fact]
    public void Fit_keepsVisibleWindow_alsoOnSecondScreen()
    {
        Assert.Equal(2000, Geometry.Fit(new Box(2000, 100, 260, 240), Screens).X);
        Assert.Equal(-100, Geometry.Fit(new Box(-100, 100, 260, 240), Screens).X);
    }

    [Theory]
    [InlineData(5000, 100)]
    [InlineData(100, -200)]
    [InlineData(100, 2000)]
    [InlineData(-250, 100)]
    public void Fit_movesLostWindowOntoFirstScreen(int x, int y)
    {
        var r = Geometry.Fit(new Box(x, y, 260, 240), new[] { Screens[0] });
        Assert.InRange(r.X, 0, 1920 - 260);
        Assert.InRange(r.Y, 0, 1040 - 240);
    }

    [Theory]
    [InlineData("Ctrl+Alt+N", true)]
    [InlineData("ctrl + shift + f12", true)]
    [InlineData("Win+Alt+1", true)]
    [InlineData("Ctrl+F2", true)]
    [InlineData("Ctrl+C", false)]
    [InlineData("Ctrl+V", false)]
    [InlineData("Alt+F4", false)]
    [InlineData("Win+1", false)]
    [InlineData("N", false)]
    [InlineData("Shift+N", false)]
    [InlineData("Ctrl+", false)]
    [InlineData("Ctrl+F13", false)]
    [InlineData("", false)]
    public void Hotkey_parsing(string text, bool ok)
    {
        Assert.Equal(ok, HotkeyCombo.TryParse(text, out var combo));
        if (ok) { Assert.True(HotkeyCombo.TryParse(combo.ToString(), out var again)); Assert.Equal(combo, again); }
    }
}

public class ThemeTests
{
    static readonly string Dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jjokpin-theme-" + System.Guid.NewGuid().ToString("N"));

    [Xunit.Fact]
    public void Theme_is_light_by_default_and_is_saved()
    {
        var store = new JjokPin.Core.NoteStore(Dir);
        System.IO.Directory.CreateDirectory(Dir);
        Xunit.Assert.Equal("light", store.LoadSettings().Theme);
        System.IO.File.WriteAllText(System.IO.Path.Combine(Dir, "settings.json"), "{\"Hotkey\":\"Ctrl+Alt+M\"}"); // 테마·글꼴 항목이 없는 설정 파일
        var old = store.LoadSettings();
        Xunit.Assert.Equal("light", old.Theme);
        Xunit.Assert.Equal("Ctrl+Alt+M", old.Hotkey);
        old.Theme = "dark";
        store.SaveSettings(old);
        Xunit.Assert.Equal("dark", store.LoadSettings().Theme);
        System.IO.Directory.Delete(Dir, true);
    }

    [Xunit.Fact]
    public void Font_settings_keep_old_files_and_reject_bad_values()
    {
        var store = new JjokPin.Core.NoteStore(Dir);
        System.IO.Directory.CreateDirectory(Dir);
        var path = System.IO.Path.Combine(Dir, "settings.json");
        System.IO.File.WriteAllText(path, "{\"Hotkey\":\"Ctrl+Alt+M\",\"Theme\":\"dark\"}"); // 글꼴 항목이 없는 설정 파일
        var old = store.LoadSettings();
        Xunit.Assert.Equal("Malgun Gothic", old.FontFamily);
        Xunit.Assert.Equal(12.75f, old.FontSize);
        System.IO.File.WriteAllText(path, "{\"FontFamily\":\" \",\"FontSize\":500}");
        var bad = store.LoadSettings();
        Xunit.Assert.Equal("Malgun Gothic", bad.FontFamily);
        Xunit.Assert.Equal(12.75f, bad.FontSize);
        bad.FontFamily = "Gulim"; bad.FontSize = 16f;
        store.SaveSettings(bad);
        Xunit.Assert.Equal("Gulim", store.LoadSettings().FontFamily);
        Xunit.Assert.Equal(16f, store.LoadSettings().FontSize);
        System.IO.Directory.Delete(Dir, true);
    }

    [Xunit.Fact]
    public void Note_list_title_preview_search_and_time()
    {
        var text = "\r\n 장보기 \r\n• 우유\r\n\r\n사과";
        Xunit.Assert.Equal("장보기", JjokPin.Core.NoteList.Title(text));
        Xunit.Assert.Equal("우유 · 사과", JjokPin.Core.NoteList.Preview(text));
        Xunit.Assert.Equal("빈 메모", JjokPin.Core.NoteList.Title("  \r\n"));
        Xunit.Assert.True(JjokPin.Core.NoteList.Matches("Milk and 우유", "milk"));
        Xunit.Assert.False(JjokPin.Core.NoteList.Matches("우유", "빵"));
        var now = new System.DateTime(2026, 12, 16, 12, 0, 0);
        Xunit.Assert.Equal("방금 전", JjokPin.Core.NoteList.When(now.AddMinutes(-1), now));
        Xunit.Assert.Equal("오늘 10:42", JjokPin.Core.NoteList.When(new System.DateTime(2026, 12, 16, 10, 42, 0), now));
        Xunit.Assert.Equal("어제 18:20", JjokPin.Core.NoteList.When(new System.DateTime(2026, 12, 15, 18, 20, 0), now));
        Xunit.Assert.Equal("12월 1일", JjokPin.Core.NoteList.When(new System.DateTime(2026, 12, 1), now));
        Xunit.Assert.Equal("2025-01-02", JjokPin.Core.NoteList.When(new System.DateTime(2025, 1, 2), now));
    }

    [Xunit.Fact]
    public void Text_colors_have_readable_contrast()
    {
        var light = JjokPin.Core.Palette.Light;
        var dark = JjokPin.Core.Palette.Dark;
        foreach (var back in JjokPin.Core.Palette.NoteBody) Check(light.Text, back);
        foreach (var back in JjokPin.Core.Palette.NoteBar) { Check(light.Text, back); Check(light.BarText, back); }
        Check(dark.Text, dark.DarkBody);
        Check(dark.BarText, dark.DarkBar);
        foreach (var p in new[] { light, dark })
        {
            Check(p.Text, p.Surface);
            Check(p.Text, p.SurfaceHover);
            Check(p.Muted, p.Surface);
            Check(p.Text, p.Button);
            Check(p.AccentText, p.Accent);
        }
    }

    static void Check(int fore, int back)
    {
        var ratio = JjokPin.Core.Palette.Contrast(fore, back);
        Xunit.Assert.True(ratio >= 4.5, $"{fore:X6} on {back:X6}: {ratio:F2}");
    }
}

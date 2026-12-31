using System;
using System.Collections.Generic;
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
    public void Opacity_stepsThroughTheMenuValues_andStopsAtBothEnds()
    {
        var o = 1.0;
        Assert.Equal(1.0, NoteMeta.StepOpacity(o, 1));
        foreach (var expected in new[] { 0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.4 }) Assert.Equal(expected, o = NoteMeta.StepOpacity(o, -1));
        foreach (var expected in new[] { 0.5, 0.6, 0.7, 0.8, 0.9, 1.0, 1.0 }) Assert.Equal(expected, o = NoteMeta.StepOpacity(o, 1));
        Assert.Equal(0.8, NoteMeta.StepOpacity(0.75, 1)); // 파일에 손으로 적은 값은 가까운 메뉴 값으로
        Assert.Equal(0.7, NoteMeta.StepOpacity(0.75, -1));
        Assert.Equal(0.6, NoteMeta.StepOpacity(0.4, 2)); // 휠이 여러 칸을 한 번에 보낼 때
        Assert.Equal(0.4, NoteMeta.StepOpacity(0.5, -3));
    }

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

    // ── 글자 형식 ──

    string NotePath(string name) => Path.Combine(root, "notes", name);
    static readonly byte[] Korean949 = { 0xB0, 0xA1, 0xB3, 0xAA, 0x0D, 0x0A, 0x61 }; // "가나\r\na" 를 옛 메모장의 ANSI 로 저장한 것

    Note Put(string name, byte[] data)
    {
        Store().EnsureWritable();
        File.WriteAllBytes(NotePath(name), data);
        return Store().LoadAll().Single(n => n.Id + ".md" == name);
    }

    [Fact]
    public void OldKoreanFile_isReadRight_andStaysReadableAfterEditing()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var note = Put("a.md", Korean949);
        Assert.False(note.ReadOnly);
        Assert.Equal("가나\r\na", note.Text);
        Store().Save(note);
        Assert.Equal(Korean949, File.ReadAllBytes(NotePath("a.md"))); // 고치지 않으면 파일도 그대로다
        note.Text += " 추가";
        Store().Save(note);
        Assert.Equal("가나\r\na 추가", Store().LoadAll().Single().Text);
    }

    [Theory]
    [InlineData(new byte[] { 0x61, 0xFF, 0xFE, 0x81 })]
    [InlineData(new byte[] { 0x61, 0x00, 0x62, 0x00 })] // BOM 없는 UTF-16
    public void UnknownFile_isShownButNeverWritten(byte[] data)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var note = Put("a.md", data);
        Assert.True(note.ReadOnly);
        var draft = new NoteDraft(note, n => false);
        draft.Load("창에 보이는 글");
        Assert.False(draft.Take("고친 글"));
        note.Text = "어떻게든 바뀐 글";
        Store().Save(note);
        Assert.Equal(data, File.ReadAllBytes(NotePath("a.md")));
        Store().MoveToTrash(note);
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(root, "trash", "a.md")));
    }

    [Fact]
    public void Utf16WithBom_isStillRead()
    {
        var note = Put("a.md", new byte[] { 0xFF, 0xFE, 0x00, 0xAC });
        Assert.False(note.ReadOnly);
        Assert.Equal("가", note.Text);
    }

    static readonly byte[] BrokenUtf8 = { 0xEF, 0xBB, 0xBF, 0xEA, 0xB0, 0x80, 0xB0, 0xA1, 0xB3, 0xAA }; // BOM, "가", 그 뒤에 CP949
    static readonly byte[] BomThen949 = { 0xEF, 0xBB, 0xBF, 0xB0, 0xA1, 0xB3, 0xAA, 0x61 };
    static readonly byte[] BrokenUtf16 = { 0xFF, 0xFE, 0x00, 0xAC, 0x00, 0xD8, 0x61, 0x00 }; // 짝 잃은 앞 대리 문자
    static readonly byte[] OddUtf16 = { 0xFE, 0xFF, 0xAC, 0x00, 0x61 };
    public static readonly TheoryData<byte[]> BrokenWithBom = new() { BrokenUtf8, BomThen949, BrokenUtf16, OddUtf16 };

    [Theory]
    [MemberData(nameof(BrokenWithBom))]
    public void BrokenFileWithBom_isReadOnly_neverLocked_neverRescued(byte[] data)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var note = Put("a.md", data);
        Assert.True(note.ReadOnly);
        var store = Store();
        note.Text = "바뀐 글";
        store.Save(note);
        var vault = new Vault(store, 10);
        Assert.Throws<IOException>(() => vault.Lock(note, vault.Create("암호", LockMode.Selected)));
        Assert.Equal(data, File.ReadAllBytes(NotePath("a.md")));
        Assert.False(File.Exists(NotePath("a.locked")));
        File.WriteAllBytes(NotePath("a.md.tmp"), data);
        Assert.Equal(0, Store().Rescue());
        Assert.Equal(data, File.ReadAllBytes(NotePath("a.md.tmp")));
    }

    [Fact]
    public void EveryBom_isRead()
    {
        foreach (var e in new System.Text.Encoding[] { new System.Text.UTF8Encoding(true), new System.Text.UnicodeEncoding(false, true), new System.Text.UnicodeEncoding(true, true), new System.Text.UTF32Encoding(false, true), new System.Text.UTF32Encoding(true, true) })
        {
            var note = Put("a.md", e.GetPreamble().Concat(e.GetBytes("가나 😀\r\nb")).ToArray());
            Assert.Equal((false, "가나 😀\r\nb"), (note.ReadOnly, note.Text));
        }
    }

    [Theory]
    [InlineData(LockMode.Selected)]
    [InlineData(LockMode.All)]
    public void OldKoreanFile_canBeLocked(LockMode mode)
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var note = Put("a.md", Korean949);
        var store = Store();
        var vault = new Vault(store, 10);
        var keys = vault.Create("암호", mode);
        vault.Lock(note, keys);
        Assert.False(File.Exists(NotePath("a.md")));
        var again = Store().LoadAll().Single();
        vault = new Vault(Store(), 10);
        Assert.Equal(OpenResult.Ok, vault.Open(again, vault.Unlock("암호")));
        Assert.Equal("가나\r\na", again.Text);
    }

    // ── 디스크가 꽉 찼을 때 ──

    static IOException Full() => new IOException("꽉 참", unchecked((int)0x80070070));

    [Fact]
    public void DiskFull_isToldApart()
    {
        Assert.True(NoteStore.DiskFull(Full()));
        Assert.True(NoteStore.DiskFull(new IOException("", unchecked((int)0x80070027))));
        Assert.False(NoteStore.DiskFull(new IOException("다른 까닭")));
        Assert.False(NoteStore.DiskFull(new UnauthorizedAccessException()));
    }

    [Fact]
    public void NewNote_onFullDisk_leavesNoFile_andIsSavedLater()
    {
        var store = Store();
        store.EnsureWritable();
        var note = store.New(Now);
        var second = store.New(Now);
        Assert.NotEqual(note.Id, second.Id); // 파일이 아직 없어도 이름이 겹치지 않는다
        store.BeforeDisk = what => { if (what.EndsWith(".json.tmp")) throw Full(); };
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "notes")));
        note.Text = "공간이 없을 때 쓴 글";
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.Equal("공간이 없을 때 쓴 글", File.ReadAllText(NotePath(note.Id + ".md"))); // 글이 든 파일은 지우지 않는다
        store.BeforeDisk = null;
        store.Save(note);
        store.Save(second);
        Assert.Equal(new[] { "", "공간이 없을 때 쓴 글" }, Texts());
    }

    [Fact]
    public void EmptiedNote_onFullDisk_keepsItsFile()
    {
        var store = Store();
        var note = store.Create(Now);
        note.Text = "글";
        store.Save(note);
        note.Text = "";
        store.BeforeDisk = what => { if (what.EndsWith(".json.tmp")) throw Full(); };
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.True(File.Exists(NotePath(note.Id + ".md")) && File.Exists(NotePath(note.Id + ".json")));
    }

    [Theory]
    [InlineData("", ".md.tmp")]
    [InlineData("", ".json.tmp")]
    [InlineData(" \r\n", ".md.tmp")]
    public void BlankNewNote_onFullDisk_canBeDeleted(string text, string full)
    {
        var store = Store();
        store.EnsureWritable();
        var note = store.New(Now);
        store.BeforeDisk = what => { if (what.EndsWith(full)) throw Full(); };
        note.Text = text;
        Assert.Throws<IOException>(() => store.Save(note));
        store.MoveToTrash(note);
        Assert.Empty(Texts());
        Assert.Empty(Temps());
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "trash")));
    }

    [Fact]
    public void NewNoteWithText_onFullDisk_isNotDropped()
    {
        var store = Store();
        store.EnsureWritable();
        var note = store.New(Now);
        note.Text = "아직 저장하지 못한 글";
        store.BeforeDisk = what => { if (what.EndsWith(".md.tmp")) throw Full(); };
        Assert.Throws<IOException>(() => store.MoveToTrash(note));
        store.BeforeDisk = null;
        store.Save(note);
        Assert.Equal(new[] { "아직 저장하지 못한 글" }, Texts());
    }

    [Theory]
    [InlineData("")]
    [InlineData("저장된 글")]
    public void SavedNote_onFullDisk_movesToTrash(string text)
    {
        var store = Store();
        var note = store.Create(Now);
        note.Text = text;
        store.Save(note);
        store.BeforeDisk = what => { if (what.StartsWith("write ")) throw Full(); };
        store.MoveToTrash(note);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "notes")));
        Assert.Equal(text, File.ReadAllText(Path.Combine(root, "trash", note.Id + ".md")));
        Assert.True(File.Exists(Path.Combine(root, "trash", note.Id + ".json")));
    }

    [Fact]
    public void ChangedNote_onFullDisk_staysWhereItIs()
    {
        var store = Store();
        var note = store.Create(Now);
        note.Text = "옛 글";
        store.Save(note);
        note.Text = "새 글";
        store.BeforeDisk = what => { if (what.StartsWith("write ")) throw Full(); };
        Assert.Throws<IOException>(() => store.MoveToTrash(note));
        Assert.Equal(new[] { "옛 글" }, Texts());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedTitle_onFullDisk_staysWhereItIs(bool encrypted)
    {
        var store = Store();
        var note = store.Create(Now);
        note.Text = "글";
        note.Title = "옛 제목";
        store.Save(note);
        if (encrypted) { var vault = new Vault(store, 10); vault.Lock(note, vault.Create("암호", LockMode.Selected)); }
        store.BeforeDisk = what => { if (what.StartsWith("write ")) throw Full(); };
        note.Title = "새 제목";
        Assert.Throws<IOException>(() => store.MoveToTrash(note));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root, "notes")).Count(f => !f.EndsWith(".tmp")));
        note.Title = "옛 제목"; // 바뀐 것이 없으면 꽉 찼어도 옮긴다
        store.MoveToTrash(note);
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "notes"), "*" + (encrypted ? ".locked" : ".md")));
    }

    // ── 다른 프로그램이 쓰는 중인 파일 ──

    [Theory]
    [InlineData("b.md")]
    [InlineData("b.json")]
    public void FileInUse_isLeftOut_andTheOthersOpen(string busy)
    {
        foreach (var id in new[] { "a", "b", "c" }) { Put(id + ".md", NoteStore.Utf8.GetBytes("글 " + id)); File.WriteAllText(NotePath(id + ".json"), "{\"Color\":2,\"Title\":\"제목\"}"); }
        var unread = new List<string>();
        using (new FileStream(NotePath(busy), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var store = Store();
            var notes = store.LoadAll(unread);
            Assert.Equal(new[] { "a", "c" }, notes.Select(n => n.Id));
            Assert.Equal(new[] { "b.md" }, unread);
            Assert.Throws<IOException>(() => store.LoadAll());
            foreach (var n in notes) store.Save(n);
        }
        var b = Store().LoadAll().Single(n => n.Id == "b");
        Assert.Equal(("글 b", "제목", 2), (b.Text, b.Title, b.Meta.Color));
    }

    // 값 하나가 끝난 자리에서 잘리면 오류 없이 읽힌다. 읽은 만큼 쓰고, 다시 쓸 때 원본을 남긴다
    [Fact]
    public void LookCutAnywhere_isKeptAside()
    {
        var note = Store().Create(Now);
        note.Text = "글"; note.Title = "제목"; note.Meta.Color = 3; note.Meta.X = 77;
        Store().Save(note);
        var json = NotePath(note.Id + ".json");
        var whole = File.ReadAllBytes(json);
        var kept = 0;
        for (var n = 0; n < whole.Length; n++)
        {
            var cut = whole.Take(n).ToArray();
            File.WriteAllBytes(json, cut);
            var store = Store();
            var again = store.LoadAll().Single();
            if (again.Meta.Color == 3) kept++;
            store.Save(again);
            Assert.Equal(cut, File.ReadAllBytes(json + ".broken1"));
            File.Delete(json + ".broken1");
        }
        Assert.True(kept > 0);
        File.WriteAllBytes(json, whole);
        var fine = Store();
        fine.Save(fine.LoadAll().Single());
        Assert.False(File.Exists(json + ".broken1"));
    }

    // 잘린 모양 파일을 따로 남기느라 잠근 메모의 제목이 읽히는 채로 남으면 안 된다
    [Fact]
    public void CutLook_neverLeavesTheTitleOfALockedNote()
    {
        foreach (var early in new[] { true, false })
        {
            Put("a.md", NoteStore.Utf8.GetBytes("글"));
            if (early) File.WriteAllText(NotePath("a.json"), "{\"Title\":\"SECRET\",\"Color\":2");
            var store = Store(); var note = store.LoadAll().Single(); var vault = new Vault(store, 10);
            vault.Lock(note, vault.Create("암호", LockMode.Selected));
            if (!early) { File.WriteAllText(NotePath("a.json"), "{\"Title\":\"SECRET\",\"Color\":2"); store = Store(); new Vault(store, 10); store.Save(store.LoadAll().Single()); }
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) Assert.DoesNotContain("SECRET", File.ReadAllText(f));
            Directory.Delete(root, true);
        }
    }

    // ── 화면 배율 ──

    [Fact]
    public void OldLook_withoutDpi_keepsItsSize_andNewLookFollowsTheScale()
    {
        Store().EnsureWritable();
        File.WriteAllText(NotePath("a.md"), "옛 판 메모");
        File.WriteAllText(NotePath("a.json"), "{\"Color\":2,\"Height\":301,\"Width\":341,\"X\":10,\"Y\":20}");
        var note = Store().LoadAll().Single();
        Assert.Equal(0, note.Meta.Dpi);
        Assert.False(note.Meta.FitDpi(192)); // 언제 배율로 만든 것인지 모르므로 그대로 둔다
        Assert.Equal((341, 301), (note.Meta.Width, note.Meta.Height));
        Store().Save(note);
        note = Store().LoadAll().Single();
        Assert.False(note.Meta.FitDpi(96)); // 어느 배율을 다녀와도 크기를 바꾸기 전까지는 그대로다
        Assert.False(note.Meta.FitDpi(192));
        Assert.Equal((341, 301, 0), (note.Meta.Width, note.Meta.Height, note.Meta.Dpi));
        note.Meta.Dpi = 96; // 창 크기를 바꾸면 그때의 배율을 적는다
        Store().Save(note);
        note = Store().LoadAll().Single();
        Assert.True(note.Meta.FitDpi(144));
        Assert.Equal((512, 452, 144), (note.Meta.Width, note.Meta.Height, note.Meta.Dpi));
        Assert.Equal("옛 판 메모", note.Text);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(3)]
    [InlineData(int.MaxValue)]
    public void BrokenDpi_isTakenAsUnknown(int dpi)
    {
        var look = new NoteMeta { Dpi = dpi };
        Assert.False(look.FitDpi(96));
        Assert.Equal((340, 300, 0), (look.Width, look.Height, look.Dpi));
    }

    [Fact]
    public void ScaleThereAndBack_keepsTheSize()
    {
        foreach (var dpi in new[] { 120, 144, 168, 192, 240 })
            for (var width = 180; width < 900; width++)
            {
                var look = new NoteMeta { Width = width, Dpi = 96 };
                Assert.True(look.FitDpi(dpi) && look.FitDpi(96));
                Assert.Equal(width, look.Width);
            }
    }

    [Fact]
    public void Refit_keepsTheWholeNoteOnItsOwnScreen()
    {
        var screens = new[] { new Box(0, 0, 1920, 1040), new Box(1920, 0, 1920, 1080) };
        Assert.Equal(new Box(100, 50, 680, 600), Geometry.Refit(new Box(100, 50, 680, 600), screens));
        Assert.Equal(new Box(1240, 440, 680, 600), Geometry.Refit(new Box(1500, 700, 680, 600), screens));
        Assert.Equal(new Box(3160, 480, 680, 600), Geometry.Refit(new Box(3400, 700, 680, 600), screens));
        Assert.Equal(new Box(0, 0, 1920, 1040), Geometry.Refit(new Box(100, 50, 2400, 1600), screens));
        Assert.Equal(new Box(1240, 440, 680, 600), Geometry.Refit(new Box(9000, 9000, 680, 600), screens));
    }

    // ── 저장하다 남은 .md.tmp ──

    string[] Texts() => Store().LoadAll().Select(n => n.Text).OrderBy(t => t, StringComparer.Ordinal).ToArray();
    string[] Temps() => Directory.GetFiles(Path.Combine(root, "notes"), "*.tmp");

    [Fact]
    public void Leftover_withOtherText_becomesItsOwnNote()
    {
        var note = Store().Create(Now);
        note.Text = "옛 글"; note.Meta.Hidden = true; note.Meta.X = 10; note.Meta.Y = 20; note.Meta.Color = 2;
        Store().Save(note);
        File.WriteAllText(NotePath(note.Id + ".md.tmp"), "더 새로 쓴 글");
        Assert.Equal(1, Store().Rescue());
        Assert.Equal(new[] { "더 새로 쓴 글", "옛 글" }.OrderBy(t => t, StringComparer.Ordinal), Texts());
        var saved = Store().LoadAll().Single(n => n.Id != note.Id);
        Assert.Equal((false, 38, 48, 2), (saved.Meta.Hidden, saved.Meta.X, saved.Meta.Y, saved.Meta.Color));
        Assert.Empty(Temps());
        Assert.Equal(0, Store().Rescue());
    }

    [Theory]
    [InlineData("옛 글 전부")]
    [InlineData("옛 글")]
    [InlineData("")]
    public void Leftover_alreadyInTheNote_isRemoved(string left)
    {
        var note = Store().Create(Now);
        note.Text = "옛 글 전부";
        Store().Save(note);
        File.WriteAllText(NotePath(note.Id + ".md.tmp"), left);
        Assert.Equal(0, Store().Rescue());
        Assert.Equal(new[] { "옛 글 전부" }, Texts());
        Assert.Empty(Temps());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Leftover_cutInsideALetter_keepsEveryWholeLetter(int missing)
    {
        var note = Store().Create(Now);
        note.Text = "옛 글";
        Store().Save(note);
        var data = System.Text.Encoding.UTF8.GetBytes("새 글 끝");
        File.WriteAllBytes(NotePath(note.Id + ".md.tmp"), data.Take(data.Length - missing).ToArray());
        Assert.Equal(1, Store().Rescue());
        Assert.Contains("새 글 ", Texts());
        Assert.Contains("옛 글", Texts());
        Assert.Empty(Temps());
    }

    [Fact]
    public void Leftover_ofADeletedNote_goesToTheTrashWithIt()
    {
        var note = Store().Create(Now);
        note.Text = "하나";
        Store().Save(note);
        File.WriteAllText(NotePath(note.Id + ".md.tmp"), "둘");
        File.WriteAllText(NotePath(note.Id + ".md~RF1.TMP"), "셋");
        File.WriteAllText(NotePath(note.Id + "-2.md.tmp"), "다른 메모");
        Store().MoveToTrash(note);
        Assert.Equal(1, Store().Rescue());
        Assert.Equal(new[] { "다른 메모" }, Texts());
        Assert.Equal(new[] { "둘", "셋", "하나" }, Directory.GetFiles(Path.Combine(root, "trash")).Where(f => !f.EndsWith(".json")).Select(File.ReadAllText).OrderBy(t => t, StringComparer.Ordinal));
    }

    [Fact]
    public void Leftover_ofOnlyZeros_isEmpty()
    {
        var note = Store().Create(Now);
        note.Text = "글";
        Store().Save(note);
        File.WriteAllBytes(NotePath(note.Id + ".md.tmp"), new byte[50]);
        File.WriteAllBytes(NotePath("20260101-000001.md.tmp"), new byte[50]);
        Assert.Equal(0, Store().Rescue());
        Assert.Empty(Temps());
        Assert.Equal(new[] { "글" }, Texts());
    }

    [Fact]
    public void Leftover_withoutItsNote_comesBackAsThatNote()
    {
        Store().EnsureWritable();
        File.WriteAllText(NotePath("20260101-000001.md.tmp"), "하나뿐인 글");
        Assert.Equal(1, Store().Rescue());
        var note = Store().LoadAll().Single();
        Assert.Equal(("20260101-000001", "하나뿐인 글"), (note.Id, note.Text));
    }

    [Fact]
    public void Leftover_ofALockedNote_orUnreadable_isLeftAlone()
    {
        Store().EnsureWritable();
        File.WriteAllText(NotePath("a.locked"), "잠긴 파일");
        File.WriteAllText(NotePath("a.md.tmp"), "글");
        File.WriteAllBytes(NotePath("b.md.tmp"), new byte[] { 0xFF, 0x61 });
        Assert.Equal(0, Store().Rescue());
        Assert.Equal(2, Temps().Length);
    }

    [Fact]
    public void Saving_neverOverwritesALeftoverWithOtherText()
    {
        var note = Store().Create(Now);
        File.WriteAllText(NotePath(note.Id + ".md.tmp"), "남의 글");
        var store = Store();
        note.Text = "하나"; store.Save(note);
        note.Text = "둘"; store.Save(note);
        Assert.Equal("남의 글", File.ReadAllText(Assert.Single(Temps())));
        Assert.Equal(1, Store().Rescue());
        Assert.Equal(new[] { "남의 글", "둘" }, Texts());
    }

    [Fact]
    public void Saving_againAfterAFailedWrite_usesTheSameTempFile()
    {
        var store = Store();
        var note = store.Create(Now);
        note.Text = "처음 쓴 글";
        store.BeforeDisk = what => { if (what.StartsWith("replace")) throw new IOException("꺼짐"); };
        Assert.Throws<IOException>(() => store.Save(note));
        note.Text = "고쳐 쓴 글";
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.Single(Temps());
        store.BeforeDisk = null;
        store.Save(note);
        Assert.Empty(Temps());
        Assert.Equal(new[] { "고쳐 쓴 글" }, Texts());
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
    public void BrokenJson_isKeptAsideWhenTheLookIsWrittenAgain()
    {
        const string cut = "{\"Color\":1,\"X\":", again = "{\"Color\":2,\"X\":";
        var json = NotePath("a.json");
        Put("a.md", NoteStore.Utf8.GetBytes("글"));
        foreach (var text in new[] { cut, again })
        {
            File.WriteAllText(json, text);
            var store = Store();
            var note = store.LoadAll().Single();
            Assert.Equal("글", note.Text);
            Assert.Equal(text, File.ReadAllText(json)); // 켜기만 해서는 파일을 바꾸지 않는다
            store.Save(note);
            store.Save(note);
        }
        Assert.Equal(cut, File.ReadAllText(json + ".broken1"));
        Assert.Equal(again, File.ReadAllText(json + ".broken2"));
        Assert.Equal(new[] { "a.json", "a.json.broken1", "a.json.broken2", "a.md" }, Directory.GetFiles(Path.Combine(root, "notes")).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal("글", Store().LoadAll().Single().Text);
    }

    [Fact]
    public void BrokenJson_isNeverOverwrittenWhenItCannotBeKeptAside()
    {
        Put("a.md", NoteStore.Utf8.GetBytes("글"));
        File.WriteAllText(NotePath("a.json"), "{ broken");
        var store = Store();
        var note = store.LoadAll().Single();
        note.Text = "고친 글";
        store.BeforeDisk = what => { if (what == "move a.json") throw new IOException("다른 프로그램이 쓰는 중"); };
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.Equal("{ broken", File.ReadAllText(NotePath("a.json")));
        Assert.Equal("고친 글", File.ReadAllText(NotePath("a.md")));
        store.BeforeDisk = null;
        store.Save(note);
        Assert.Equal("{ broken", File.ReadAllText(NotePath("a.json.broken1")));
    }

    [Fact]
    public void BrokenSettings_openWithDefaultsAndAreKeptAside()
    {
        Store().EnsureWritable();
        var path = Path.Combine(root, "settings.json");
        File.WriteAllText(path, "{\"Theme\":\"da");
        var store = Store();
        var settings = store.LoadSettings();
        Assert.Equal(Settings.LightTheme, settings.Theme);
        store.SaveSettings(settings);
        Assert.Equal("{\"Theme\":\"da", File.ReadAllText(path + ".broken1"));
        Assert.Equal(Settings.LightTheme, Store().LoadSettings().Theme);
    }

    [Fact]
    public void UnreadableSettings_hideFromCapture()
    {
        Store().EnsureWritable();
        var path = Path.Combine(root, "settings.json");
        Assert.False(Store().LoadSettings().HideFromCapture); // 처음 켤 때
        foreach (var text in new[] { "", "null", "{\"HideFromCapture\":tr", "{\"AutoLockMinutes\":5,],\"FontSize\":10}" })
        {
            File.WriteAllText(path, text);
            Assert.True(Store().LoadSettings().HideFromCapture, text);
        }
        File.WriteAllText(path, "{\"HideFromCapture\":false}");
        Assert.False(Store().LoadSettings().HideFromCapture);
    }

    [Fact]
    public void SettingsCutAnywhere_hideFromCapture_andTheFileIsKept()
    {
        Store().EnsureWritable();
        var path = Path.Combine(root, "settings.json");
        Store().SaveSettings(new Settings { HideFromCapture = true });
        var whole = File.ReadAllBytes(path);
        for (var n = 0; n < whole.Length; n++)
            foreach (var zeros in new[] { 0, whole.Length - n }) // 뒤가 없거나, 전원이 끊겨 0 으로 채워졌거나
            {
                var cut = whole.Take(n).Concat(new byte[zeros]).ToArray();
                File.WriteAllBytes(path, cut);
                var store = Store();
                var settings = store.LoadSettings();
                Assert.True(settings.HideFromCapture, n + " " + zeros);
                store.SaveSettings(settings);
                Assert.Equal(cut, File.ReadAllBytes(path + ".broken1"));
                File.Delete(path + ".broken1");
            }
    }

    [Fact]
    public void WholeSettings_areReadAsTheyAre()
    {
        Store().EnsureWritable();
        var path = Path.Combine(root, "settings.json");
        const string old = "{\"Hotkey\":\"Ctrl+Alt+M\"}"; // 가리기 항목이 없던 판
        foreach (var data in new[] { NoteStore.Utf8.GetBytes(old), NoteStore.Utf8.GetBytes(old + "\r\n\t ") })
        {
            File.WriteAllBytes(path, data);
            var store = Store();
            var settings = store.LoadSettings();
            Assert.Equal(("Ctrl+Alt+M", false), (settings.Hotkey, settings.HideFromCapture));
            store.SaveSettings(settings);
            Assert.False(File.Exists(path + ".broken1"));
        }
    }

    [Fact]
    public void StrayBracketInJson_opensWithTheDefaultLook()
    {
        const string stray = "{\"Width\":12,],\"X\":4}";
        Put("a.md", NoteStore.Utf8.GetBytes("글"));
        File.WriteAllText(NotePath("a.json"), stray);
        var store = Store();
        var note = store.LoadAll().Single();
        Assert.Equal("글", note.Text);
        store.Save(note);
        Assert.Equal(stray, File.ReadAllText(NotePath("a.json.broken1")));
    }

    [Fact]
    public void WrappedJsonErrors_areBrokenJson()
    {
        Assert.True(NoteStore.BadJson(new System.Reflection.TargetInvocationException(new System.Xml.XmlException())));
        Assert.False(NoteStore.BadJson(new System.Reflection.TargetInvocationException(new OutOfMemoryException())));
        Assert.False(NoteStore.BadJson(new System.Reflection.TargetInvocationException(null)));
    }

    [Fact]
    public void Unwritable_showsWhileTheTextCannotBeSaved()
    {
        Put("a.md", NoteStore.Utf8.GetBytes("글"));
        Put("b.md", NoteStore.Utf8.GetBytes("글"));
        File.SetAttributes(NotePath("a.md"), FileAttributes.ReadOnly);
        var store = Store();
        Assert.Equal(new[] { true, false }, store.LoadAll().Select(n => n.Unwritable));

        var note = store.LoadAll().Last();
        note.Text = "고친 글";
        store.BeforeDisk = what => { if (what == "replace b.md") throw new UnauthorizedAccessException(); };
        Assert.Throws<UnauthorizedAccessException>(() => store.Save(note));
        Assert.True(note.Unwritable);
        store.BeforeDisk = what => { if (what == "replace b.md") throw new IOException("꽉 참"); };
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.False(note.Unwritable); // 읽기 전용이 아니라 다른 까닭이다
        store.BeforeDisk = null;
        store.Save(note);
        Assert.False(note.Unwritable);

        // 읽기 전용을 풀면 다음 저장 때 사라진다
        var a = store.LoadAll().First();
        File.SetAttributes(NotePath("a.md"), FileAttributes.Normal);
        store.Save(a);
        Assert.False(a.Unwritable);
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

    [Fact]
    public void Hotkeys_old_file_new_file_and_cleared()
    {
        Store().EnsureWritable();
        var path = System.IO.Path.Combine(root, "settings.json");
        System.IO.File.WriteAllText(path, "{\"Hotkey\":\"Ctrl+F12\",\"Theme\":\"dark\"}"); // 1.1.0 이 쓴 파일
        var old = Store().LoadSettings();
        Assert.Equal(new[] { "Ctrl+F12", "", "", "", "", "" }, old.Hotkeys);
        Store().SaveSettings(old);
        Assert.DoesNotContain("HotkeyShowAll", System.IO.File.ReadAllText(path)); // 정하지 않은 것은 적지 않는다
        old.Hotkeys = new[] { "", "Ctrl+Alt+A", "", "Ctrl+Alt+P", "Ctrl+Alt+L", "Ctrl+Alt+K" };
        Store().SaveSettings(old);
        var text = System.IO.File.ReadAllText(path);
        Assert.Contains("\"Hotkey\":\"\"", text); // 1.1.0 은 이 항목을 읽는다. 없으면 지운 단축키가 기본값으로 되살아난다
        var again = Store().LoadSettings();
        Assert.Equal(new[] { "", "Ctrl+Alt+A", "", "Ctrl+Alt+P", "Ctrl+Alt+L", "Ctrl+Alt+K" }, again.Hotkeys);
        Assert.Equal("dark", again.Theme);
        Assert.Equal(new[] { "Ctrl+Alt+N", "", "", "", "", "" }, new Settings().Hotkeys);
        System.IO.File.WriteAllText(path, "{\"Hotkey\":null,\"HotkeyLock\":null}");
        Assert.Equal(new[] { "", "", "", "", "", "" }, Store().LoadSettings().Hotkeys);
    }

    [Fact]
    public void Settings_appLockSurvivesRestart_andBrokenFileStartsLocked()
    {
        Assert.False(Store().LoadSettings().AppLocked); // 처음 켤 때
        Assert.False(Store().LoadSettings().Unread);
        Store().SaveSettings(new Settings { AppLocked = true, AutoLockApp = true });
        var again = Store().LoadSettings();
        Assert.True(again.AppLocked && again.AutoLockApp);
        System.IO.File.WriteAllText(System.IO.Path.Combine(root, "settings.json"), "{\"AppLoc");
        Assert.True(Store().LoadSettings().AppLocked);
        Assert.True(Store().LoadSettings().Unread);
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

    // 새로 정할 때만 막는다. 1.1.0 에서 이미 저장해 둔 조합은 계속 쓸 수 있어야 한다
    [Theory]
    [InlineData(HotkeyCombo.Ctrl | HotkeyCombo.Alt, 'N', true)]
    [InlineData(HotkeyCombo.Ctrl, 0x70, true)]
    [InlineData(HotkeyCombo.Alt | HotkeyCombo.Shift, '3', true)]
    [InlineData(HotkeyCombo.Ctrl, 'N', false)]
    [InlineData(HotkeyCombo.Shift, 0x70, false)]
    [InlineData(HotkeyCombo.Alt, 0x73, false)]
    [InlineData(HotkeyCombo.Ctrl, 0x73, false)]
    [InlineData(HotkeyCombo.Ctrl | HotkeyCombo.Alt, 0x7B, false)]
    [InlineData(HotkeyCombo.Ctrl | HotkeyCombo.Win, 'N', false)]
    [InlineData(HotkeyCombo.Ctrl | HotkeyCombo.Alt, 0x20, false)]
    [InlineData(HotkeyCombo.Ctrl | HotkeyCombo.Alt, 0xE5, false)]
    public void Hotkey_refused_when_chosen(int modifiers, int key, bool ok)
    {
        var reason = HotkeyCombo.Refuse(new HotkeyCombo { Modifiers = modifiers, Key = key });
        Assert.Equal(ok, reason == null);
        Assert.NotEqual("", reason);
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
        Xunit.Assert.Equal("새 메모", JjokPin.Core.NoteList.Title("  \r\n"));
        // 미리보기에도 꾸밈 기호가 보이지 않는다. 짝이 없는 기호와 코드 블록 안의 글은 그대로다
        Xunit.Assert.Equal("작은 제목 · 굵게 기울임 지움 코드 · 할 일", JjokPin.Core.NoteList.Preview("제목\r\n## 작은 제목\r\n**굵게** *기울임* ~~지움~~ `코드`\r\n- [ ] 할 일\r\n넷째"));
        Xunit.Assert.Equal("인용 · 1. 첫째 · 3 * 4 ** 5", JjokPin.Core.NoteList.Preview("제목\n> 인용\n1. 첫째\n3 * 4 ** 5"));
        Xunit.Assert.Equal("# 주석 **a** · 밖", JjokPin.Core.NoteList.Preview("제목\n```sh\n# 주석 **a**\n```\n**밖**"));
        Xunit.Assert.Equal("# 안", JjokPin.Core.NoteList.Preview("```\n# 안\n```"));
        Xunit.Assert.Equal("", JjokPin.Core.NoteList.Preview("제목뿐"));
        Xunit.Assert.True(JjokPin.Core.NoteList.Matches("제목\n**굵게**", "**굵게**")); // 검색은 적은 글 그대로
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

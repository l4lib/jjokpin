using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using JjokPin.Core;
using Xunit;

/// <summary>따로 정한 제목. 잠긴 메모의 제목은 글처럼 어디에도 읽히게 남으면 안 된다. 글과 제목은 모두 지어낸 것이다.</summary>
public sealed class TitleTests : IDisposable
{
    const string Pass = "암호 one", Next = "암호 two", Name = "은밀한제목", Body = "비밀본문\r\n둘째 줄";
    static readonly DateTime Now = new DateTime(2026, 12, 29, 10, 0, 0);
    readonly string root = Path.Combine(Path.GetTempPath(), "jjokpin-title-" + Guid.NewGuid().ToString("N"));
    string Notes => Path.Combine(root, "notes");
    string Trash => Path.Combine(root, "trash");

    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    NoteStore Store() { var s = new NoteStore(root); s.EnsureWritable(); return s; }
    static Vault Open(NoteStore s) => new Vault(s, 10);

    static Note Add(NoteStore store, string text, string title)
    {
        var n = store.New(Now);
        n.Text = text;
        n.Title = title;
        store.Save(n);
        return n;
    }

    // 파일 이름과 내용 어디에도 없다
    void Nowhere(params string[] secrets)
    {
        foreach (var path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            foreach (var secret in secrets)
                foreach (var enc in new[] { Encoding.UTF8, Encoding.Unicode })
                    Assert.True(File.ReadAllBytes(path).AsSpan().IndexOf(enc.GetBytes(secret)) < 0 && !path.Contains(secret), secret + " 이 남아 있음: " + Path.GetFileName(path));
    }

    [Fact]
    public void PlainNote_keepsTitle_andTextFileIsUntouched()
    {
        var a = Add(Store(), Body, Name);
        Assert.Equal(Body, File.ReadAllText(Path.Combine(Notes, a.Id + ".md")));
        var again = Store().LoadAll().Single();
        Assert.Equal(Name, again.Title);
        Assert.Equal(Name, NoteList.Title(again, Reveal.Plain));
        Assert.Equal(Name, NoteList.WindowTitle(again, Reveal.Plain));
        Assert.Equal(Name, NoteList.Heading(again, false));
        Assert.True(NoteList.Matches(again, "은밀", Reveal.Plain) && NoteList.Matches(again, "둘째", Reveal.Plain));
        again.Title = null; // 비우면 첫 줄로 돌아간다
        Store().Save(again);
        Assert.Equal("비밀본문", NoteList.Title(Store().LoadAll().Single(), Reveal.Plain));
        Assert.DoesNotContain("Title", File.ReadAllText(Path.Combine(Notes, a.Id + ".json")));
    }

    [Theory]
    [InlineData("", "새 메모")]
    [InlineData(" \r\n\r\n", "새 메모")]
    [InlineData("# **굵은** 제목\r\n글", "굵은 제목")]
    [InlineData("- [ ] ~~할~~ 일", "할 일")]
    public void WithoutTitle_firstLineWithoutMarks_everywhere(string text, string expected)
    {
        var n = new Note { Text = text };
        Assert.Equal(expected, NoteList.Title(n, Reveal.Plain));
        Assert.Equal(expected, NoteList.WindowTitle(n, Reveal.Plain));
        Assert.Equal(expected, NoteList.Heading(n, false));
    }

    [Fact]
    public void LongTitle_isCut_withoutHalfLetters()
    {
        Assert.Equal(60, NoteMeta.CleanTitle(new string('가', 80)).Length);
        Assert.Equal(new string('가', 59), NoteMeta.CleanTitle(new string('가', 59) + "😀"));
        Assert.Null(NoteMeta.CleanTitle(" \t\r\n "));
        Assert.Equal("가 나", NoteMeta.CleanTitle(" 가\r\n 나 "));
        Assert.EndsWith("…", NoteList.Title(new Note { Text = new string('나', 200) }, Reveal.Plain));
    }

    [Fact]
    public void Lock_hidesTitleEverywhere_andBringsItBack()
    {
        var store = Store();
        var a = Add(store, Body, Name);
        var vault = Open(store);
        var keys = vault.Create(Pass, LockMode.Selected);
        vault.Lock(a, keys);
        Nowhere(Name, "비밀본문");
        Assert.Equal(Name, a.Title);
        // 풀려 있을 때: 메모 안에서만 보이고 작업 표시줄과 목록에는 나오지 않는다
        Assert.Equal(Name, NoteList.Heading(a, false));
        Assert.Equal("잠긴 메모", NoteList.WindowTitle(a, Reveal.Plain));
        Assert.Equal("잠긴 메모", NoteList.Title(a, Reveal.Plain));
        Assert.False(NoteList.Matches(a, "은밀", Reveal.Plain));

        a.Title = "바꾼" + Name; // 글은 그대로고 제목만 바꿨다
        Assert.Throws<InvalidOperationException>(() => vault.Close(a));
        store.Save(a);
        vault.Close(a);
        Nowhere(Name, "비밀본문");
        Assert.Null(a.Title);
        Assert.Null(a.Meta.Title);
        Assert.Equal("잠긴 메모", NoteList.Heading(a, false));
        store.Save(a); // 잠긴 채 색이나 위치만 저장해도 제목은 남아 있다
        Nowhere(Name);

        var b = Store().LoadAll().Single();
        Assert.Null(b.Title);
        Assert.Equal(OpenResult.Ok, vault.Open(b, vault.Unlock(Pass)));
        Assert.Equal("바꾼" + Name, b.Title);
        Assert.Equal(Body, b.Text);

        List<string> skipped;
        keys = vault.ChangePassword(vault.Unlock(Pass), Next, new[] { b }, out skipped);
        Nowhere(Name);
        vault.Unprotect(b);
        var c = Store().LoadAll().Single();
        Assert.False(c.Encrypted);
        Assert.Equal("바꾼" + Name, c.Title);
        Assert.Equal(Body, File.ReadAllText(Path.Combine(Notes, b.Id + ".md")));
    }

    [Fact]
    public void WithoutTitle_lockedFileIsAsBefore_andOldFilesOpen()
    {
        var store = Store();
        var a = Add(store, Body, null);
        var vault = Open(store);
        var keys = vault.Create(Pass, LockMode.Selected);
        vault.Lock(a, keys);
        byte[] payload;
        Assert.True(LockFile.OpenBody(File.ReadAllBytes(store.PathOf(a)), a.Key, out payload));
        Assert.Equal(Encoding.UTF8.GetBytes(Body), payload); // 제목이 없던 판이 만든 파일과 같다
        var b = Store().LoadAll().Single();
        Assert.Equal(OpenResult.Ok, vault.Open(b, keys));
        Assert.Equal(Body, b.Text);
        Assert.Null(b.Title);
    }

    [Fact]
    public void EmptyNoteWithTitle_canBeLockedAndUnprotected()
    {
        var store = Store();
        var a = Add(store, "", Name);
        var vault = Open(store);
        vault.Lock(a, vault.Create(Pass, LockMode.Selected));
        Nowhere(Name);
        vault.Unprotect(a);
        Assert.Equal(Name, Store().LoadAll().Single().Title);
        Assert.Equal(0, new FileInfo(Path.Combine(Notes, a.Id + ".md")).Length);
    }

    [Fact]
    public void LockEverything_hidesTitlesInTrash_andInLeftovers()
    {
        var store = Store();
        Add(store, Body, Name);
        var gone = Add(store, "버린 글", Name + "2");
        store.MoveToTrash(gone);
        var notes = store.LoadAll();
        // 저장하다 남은 모양 파일들
        File.WriteAllText(Path.Combine(Notes, notes[0].Id + ".json.tmp"), "{\"Title\":\"" + Name);
        File.WriteAllText(Path.Combine(Notes, notes[0].Id + ".json~RF12.TMP"), "{\"Title\":\"" + Name + "\"}");
        File.WriteAllText(Path.Combine(Notes, notes[0].Id + ".json.broken1"), "{\"Title\":\"" + Name);
        File.WriteAllText(Path.Combine(Notes, "orphan.json"), "{\"Title\":\"" + Name + "\"}");
        var vault = Open(store);
        var keys = vault.Create(Pass, LockMode.Selected);
        Assert.Empty(vault.LockEverything(keys, notes));
        Nowhere(Name, "버린 글", "비밀본문");

        File.Move(Path.Combine(Trash, gone.Id + ".locked"), Path.Combine(Notes, gone.Id + ".locked"));
        var back = Store().LoadAll().Single(n => n.Id == gone.Id);
        Assert.Equal(OpenResult.Ok, vault.Open(back, keys));
        Assert.Equal(Name + "2", back.Title);
        Assert.Equal("버린 글", back.Text);
    }

    // 디스크를 바꾸는 단계마다 꺼 본다. 글과 제목은 살아 있고, 다시 켜서 정리한 뒤에는 읽히는 제목이 없다
    [Theory]
    [InlineData("lock")]
    [InlineData("unprotect")]
    [InlineData("rename")]
    [InlineData("password")]
    [InlineData("trash")]
    public void CutAtEveryStep_titleAndTextSurvive(string work)
    {
        for (var cut = 1; ; cut++)
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var store = Store();
            var a = Add(store, Body, Name);
            var vault = Open(store);
            var mode = work == "trash" ? LockMode.All : LockMode.Selected;
            var keys = vault.Create(Pass, LockMode.Selected);
            if (work == "trash") store.MoveToTrash(a);
            else if (work != "lock") vault.Lock(a, keys);
            var step = 0;
            var off = false;
            store.BeforeDisk = what => { if (off || ++step == cut) { off = true; throw new OperationCanceledException(what); } };
            var done = false;
            try
            {
                List<string> skipped;
                if (work == "lock") vault.Lock(a, keys);
                else if (work == "unprotect") vault.Unprotect(a);
                else if (work == "password") vault.ChangePassword(keys, Next, new[] { a }, out skipped);
                else if (work == "trash") vault.LockEverything(keys, new List<Note>());
                else { a.Title = "새" + Name; store.Save(a); }
                done = !off;
            }
            catch (OperationCanceledException) { }

            // 다시 켠다
            var note = cut + " " + work;
            var again = Store();
            var opened = Open(again);
            Assert.Equal(work == "trash" && !(cut == 1 || cut == 2) ? mode : LockMode.Selected, opened.Mode);
            // 잠긴 파일이 있으면 암호를 넣기 전에도 읽히는 제목은 없다
            foreach (var dir in new[] { Notes, Trash })
                foreach (var locked in Directory.GetFiles(dir, "*.locked"))
                    foreach (var look in Directory.GetFiles(dir, Path.GetFileNameWithoutExtension(locked) + ".json*"))
                        Assert.DoesNotContain(Name, File.ReadAllText(look));
            if (work == "trash")
            {
                if (opened.Mode == LockMode.All)
                {
                    Assert.Empty(opened.Finish(opened.Unlock(Pass), new List<Note>()));
                    Nowhere(Name, "비밀본문");
                    File.Move(Path.Combine(Trash, a.Id + ".locked"), Path.Combine(Notes, a.Id + ".locked"));
                    var restored = Store().LoadAll().Single();
                    Assert.Equal(OpenResult.Ok, opened.Open(restored, opened.Unlock(Pass)));
                    Assert.True(restored.Title == Name && restored.Text == Body, note);
                }
            }
            else
            {
                var ring = opened.Unlock(Pass) ?? opened.Unlock(Next);
                var notes = again.LoadAll();
                Assert.Empty(opened.Finish(ring, notes));
                var one = notes.Single();
                Assert.Equal(OpenResult.Ok, opened.Open(one, ring));
                Assert.True(one.Text == Body, note);
                Assert.True(one.Title == Name || work == "rename" && one.Title == "새" + Name, note + " " + one.Title);
                if (one.Encrypted) Nowhere(Name, "비밀본문");
            }
            if (!done) continue;
            Assert.True(cut > 2, note);
            return;
        }
    }

    // 지우기와 쓰기가 막힌 경우(꺼진 것이 아니라 오류)에도 글과 제목이 남는다
    [Theory]
    [InlineData("lock")]
    [InlineData("unprotect")]
    public void FailAtEveryStep_titleAndTextSurvive(string work)
    {
        for (var cut = 1; ; cut++)
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var store = Store();
            var a = Add(store, Body, Name);
            var vault = Open(store);
            var keys = vault.Create(Pass, LockMode.Selected);
            if (work == "unprotect") vault.Lock(a, keys);
            var step = 0;
            store.BeforeDisk = what => { if (++step == cut) throw new IOException(what); };
            var failed = false;
            try { if (work == "lock") vault.Lock(a, keys); else vault.Unprotect(a); }
            catch (IOException) { failed = true; }
            store.BeforeDisk = null;
            Assert.Equal(Name, a.Title);
            Assert.Equal(Body, a.Text);
            if (a.Encrypted) Nowhere(Name, "비밀본문");
            store.Save(a);
            if (a.Encrypted) Nowhere(Name, "비밀본문");
            var again = Store().LoadAll().Single();
            Assert.Equal(OpenResult.Ok, vault.Open(again, keys));
            Assert.True(again.Title == Name && again.Text == Body, cut + " " + work + " " + again.Title);
            if (!failed) { Assert.True(cut > 4); return; }
        }
    }

    // 모양 파일의 제목을 지운 뒤 남은 파일을 못 지워 잠그기가 멈추면, 지운 제목을 바로 되돌린다
    [Fact]
    public void LockStopsAfterTitleIsCleared_titleComesBackWithoutSaving()
    {
        var hit = 0;
        for (var i = 0; i < 20 && hit < 3; i++) // 폴더를 읽는 순서는 정해져 있지 않아, 제목을 먼저 지운 경우가 나올 때까지 한다
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var store = Store();
            var a = Add(store, Body, Name);
            var vault = Open(store);
            var keys = vault.Create(Pass, LockMode.Selected);
            var look = Path.Combine(Notes, a.Id + ".json");
            for (var n = 0; n < 6; n++) File.Copy(look, look + ".broken" + (n == 0 ? "" : n.ToString()));
            store.BeforeDisk = what =>
            {
                if (!what.StartsWith("delete ") || !what.Contains(".broken") || File.ReadAllText(look).Contains("\"Title\"")) return;
                hit++;
                throw new IOException(what);
            };
            try { vault.Lock(a, keys); } catch (IOException) { }
            store.BeforeDisk = null;
            if (a.Encrypted) continue;
            var again = Store().LoadAll().Single(n => n.Id == a.Id);
            Assert.False(again.Encrypted);
            Assert.Equal(Name, again.Title);
            Assert.Equal(Body, again.Text);
        }
        Assert.True(hit > 0);
    }

    [Theory]
    [InlineData(12.75f, 1, 12.75f, 13.75f)]
    [InlineData(12f, 1, 12.75f, 12.75f)] // 기본 크기를 건너뛰지 않는다
    [InlineData(13f, -1, 12.75f, 12.75f)]
    [InlineData(8f, -1, 12.75f, 8f)]
    [InlineData(36f, 1, 12.75f, 36f)]
    public void StepFont_cases(float size, int by, float normal, float expected) => Assert.Equal(expected, NoteMeta.StepFont(size, by, normal));

    [Fact]
    public void Zoom_isAgainstTheNormalSize()
    {
        Assert.Equal(100, NoteMeta.Zoom(12.75f, 12.75f));
        Assert.Equal(200, NoteMeta.Zoom(25.5f, 12.75f));
        Assert.Equal(63, NoteMeta.Zoom(8f, 12.75f));
    }
}

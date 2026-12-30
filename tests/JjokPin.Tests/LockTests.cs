using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using JjokPin.Core;
using Xunit;

/// <summary>메모 잠금. 시험용 글은 모두 지어낸 것이고, 반복 횟수는 빠르게 하려고 줄였다.</summary>
public sealed class LockTests : IDisposable
{
    const string Old = "옛날 암호 one", New = "새로운 암호 two", Secret = "비밀글";
    const int Fast = 10;
    static readonly DateTime Now = new DateTime(2026, 12, 23, 10, 0, 0);
    readonly List<string> roots = new List<string>();
    string root;

    public LockTests()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance); // 이 시험만 골라 돌려도 옛 한글 형식을 읽게
        root = NewRoot();
    }
    public void Dispose() { foreach (var r in roots) if (Directory.Exists(r)) Directory.Delete(r, true); }

    string NewRoot()
    {
        var r = Path.Combine(Path.GetTempPath(), "jjokpin-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(r);
        roots.Add(r);
        return r;
    }

    NoteStore Store() => new NoteStore(root);
    Vault Open(NoteStore s) => new Vault(s, Fast);
    string Notes => Path.Combine(root, "notes");
    string Trash => Path.Combine(root, "trash");

    static Note Add(NoteStore store, string text)
    {
        var n = store.Create(Now);
        n.Text = text;
        store.Save(n);
        return n;
    }

    static string Body(int i) => Secret + i + "\r\n둘째 줄 " + i;

    /// <summary>글이 파일 어디에도(이름 포함) 없어야 한다. 윈도우 글자 방식(UTF-16)으로도 찾아본다.</summary>
    static void NoPlaintext(string root, string secret = Secret)
    {
        foreach (var path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain(secret, Path.GetFileName(path));
            var data = File.ReadAllBytes(path);
            foreach (var enc in new[] { Encoding.UTF8, Encoding.Unicode })
                Assert.True(data.AsSpan().IndexOf(enc.GetBytes(secret)) < 0, "글이 남아 있음: " + path);
        }
    }

    // 디스크가 꽉 차 파일이 아직 없는 새 잠금 메모도 암호를 바꾸면 새 암호로 열려야 한다
    [Fact]
    public void NoteNotYetOnDisk_followsThePasswordChange()
    {
        var store = Store();
        store.EnsureWritable();
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        var note = store.New(Now, keys.Current);
        store.BeforeDisk = what => { if (what.EndsWith(".json.tmp")) throw new IOException("꽉 참"); };
        Assert.Throws<IOException>(() => store.Save(note));
        Assert.Empty(Directory.GetFiles(Notes));
        store.BeforeDisk = null;
        List<string> skipped;
        vault.ChangePassword(keys, New, new[] { note }, out skipped);
        note.Text = Body(1);
        store.Save(note);
        NoPlaintext(root);
        var again = Store().LoadAll().Single();
        vault = Open(Store());
        Assert.Equal(OpenResult.Ok, vault.Open(again, vault.Unlock(New)));
        Assert.Equal(Body(1), again.Text);
    }

    [Fact]
    public void BlankLockedNote_onFullDisk_canBeDeleted()
    {
        var store = Store();
        store.EnsureWritable();
        var keys = Open(store).Create(Old, LockMode.All);
        var note = store.New(Now, keys.Current);
        var saved = store.Create(Now, keys.Current);
        store.BeforeDisk = what => { if (what.StartsWith("replace ")) throw new IOException("꽉 참", unchecked((int)0x80070070)); };
        store.MoveToTrash(note);
        Assert.Equal(new[] { saved.Id + ".json", saved.Id + ".locked" }, Directory.GetFiles(Notes).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
        store.MoveToTrash(saved);
        Assert.Empty(Directory.GetFiles(Notes));
        Assert.True(File.Exists(Path.Combine(root, "trash", saved.Id + ".locked")));
    }

    // ── 암호와 파일 모양 ──

    [Fact]
    public void Pbkdf2_matchesPublishedVectors()
    {
        // RFC 7914 11절의 PBKDF2-HMAC-SHA256 값
        var a = Pbkdf2.Managed(Encoding.ASCII.GetBytes("passwd"), Encoding.ASCII.GetBytes("salt"), 1, 64);
        Assert.Equal("55AC046E56E3089FEC1691C22544B605F94185216DDE0465E68B9D57C20DACBC", Convert.ToHexString(a, 0, 32));
        var b = Pbkdf2.Sha256(Encoding.ASCII.GetBytes("Password"), Encoding.ASCII.GetBytes("NaCl"), 80000, 64);
        Assert.Equal("4DDCD8F60B98BE21830CEE5EF22701F9641A4418D04C0414AEFF08876B34AB56", Convert.ToHexString(b, 0, 32));
        Assert.True(MasterKey.DefaultIterations >= 600000);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("1234")]
    [InlineData("aaaa")]
    [InlineData(" ")]
    [InlineData("가")]
    [InlineData("우리집 고양이 이름")]
    public void AnyPasswordButEmpty_isAccepted_andOpensAgain(string password)
    {
        Assert.Null(Vault.Refuse(password));
        var store = Store();
        var a = Add(store, Body(0));
        var vault = Open(store);
        Assert.Empty(vault.LockEverything(vault.Create(Old, LockMode.All), new List<Note> { a })); // 전에 정한 암호
        List<string> skipped;
        vault.ChangePassword(vault.Unlock(Old), password, new List<Note> { a }, out skipped);
        Assert.Empty(skipped);
        Assert.Null(Open(Store()).Unlock(Old));
        Assert.Null(Open(Store()).Unlock(password + "x"));
        Recover(password, 1);
    }

    [Fact]
    public void EmptyPassword_isRefused() => Assert.NotNull(Vault.Refuse(""));

    [Fact]
    public void SamePassword_typedAsDecomposedHangul_opens()
    {
        var store = Store();
        Open(store).Create("한글 암호입니다", LockMode.Selected);
        Assert.NotNull(Open(store).Unlock("한글 암호입니다".Normalize(NormalizationForm.FormD)));
    }

    // ── 고른 메모만 ──

    [Fact]
    public void LockedNote_opensOnlyWithPassword_andOthersStayPlain()
    {
        var store = Store();
        var a = Add(store, Body(1));
        var b = Add(store, "보통 메모");
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        vault.Close(a);
        Assert.True(a.Sealed);
        Assert.Equal("", a.Text);
        NoPlaintext(root);
        Assert.Equal("보통 메모", File.ReadAllText(Path.Combine(Notes, b.Id + ".md")));

        var again = Open(Store());
        Assert.Equal(LockMode.Selected, again.Mode);
        var note = Store().LoadAll().Single(n => n.Id == a.Id);
        Assert.True(note.Sealed);
        Assert.Null(again.Unlock("틀린 암호예요"));
        Assert.Equal(OpenResult.WrongPassword, again.Open(note, null, "틀린 암호예요"));
        Assert.True(note.Sealed);
        Assert.Equal(OpenResult.Ok, again.Open(note, again.Unlock(Old)));
        Assert.Equal(Body(1), note.Text);
    }

    [Fact]
    public void SavingSealedNote_neverTouchesTheText()
    {
        var store = Store();
        var a = Add(store, Body(1));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        vault.Lock(a, keys);
        vault.Close(a);
        var before = File.ReadAllBytes(Path.Combine(Notes, a.Id + ".locked"));
        a.Text = "";          // 화면을 비우는 것이 글로 들어와도
        a.Meta.Color = 3;     // 색만 저장된다
        store.Save(a);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(Notes, a.Id + ".locked")));
        Assert.Equal(3, Store().LoadAll().Single().Meta.Color);
        Assert.Equal(OpenResult.Ok, vault.Open(a, keys));
        Assert.Equal(Body(1), a.Text);
    }

    [Fact]
    public void ClosingWithUnsavedText_isRefused()
    {
        var store = Store();
        var a = Add(store, Body(1));
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        a.Text = Body(2);
        Assert.Throws<InvalidOperationException>(() => vault.Close(a));
        Assert.Equal(Body(2), a.Text);
        store.Save(a);
        vault.Close(a);
        Assert.Equal(OpenResult.Ok, vault.Open(a, vault.Unlock(Old)));
        Assert.Equal(Body(2), a.Text);
        NoPlaintext(root);
    }

    [Fact]
    public void Unprotect_givesBackPlainFile_andDropsAlias()
    {
        var store = Store();
        var a = Add(store, Body(1));
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        a.Meta.Alias = "별명";
        vault.Unprotect(a);
        Assert.False(a.Encrypted);
        Assert.Equal(Body(1), File.ReadAllText(Path.Combine(Notes, a.Id + ".md")));
        Assert.False(File.Exists(Path.Combine(Notes, a.Id + ".locked")));
        Assert.Null(Store().LoadAll().Single().Meta.Alias);
    }

    [Fact]
    public void Lock_usesTextEditedOutside_andRefusesUnknownEncoding()
    {
        var store = Store();
        var a = Add(store, "처음");
        var b = Add(store, "처음");
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        File.WriteAllText(Path.Combine(Notes, a.Id + ".md"), "밖에서\n고침");
        vault.Lock(a, keys);
        Assert.Equal("밖에서\r\n고침", a.Text);

        var ansi = new byte[] { 0x61, 0xFF, 0xFE, 0x81 }; // 어느 형식으로도 읽을 수 없다
        File.WriteAllBytes(Path.Combine(Notes, b.Id + ".md"), ansi);
        Assert.Throws<IOException>(() => vault.Lock(b, keys));
        Assert.False(b.Encrypted);
        Assert.Equal(ansi, File.ReadAllBytes(Path.Combine(Notes, b.Id + ".md")));
        Assert.False(File.Exists(Path.Combine(Notes, b.Id + ".locked")));
    }

    // ── 깨진 파일 ──

    [Fact]
    public void AnyChangedByte_isRefused_andFileIsKept()
    {
        var store = Store();
        var a = Add(store, Body(1));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        vault.Lock(a, keys);
        vault.Close(a);
        var path = Path.Combine(Notes, a.Id + ".locked");
        var good = File.ReadAllBytes(path);
        for (var i = 0; i < good.Length; i++)
        {
            var bad = (byte[])good.Clone();
            bad[i] ^= 1;
            // 반복 횟수 칸이 바뀌면 계산만 길어지므로 여기서는 건너뛰고 아래에서 따로 본다
            if (i >= 9 && i < 13) continue;
            File.WriteAllBytes(path, bad);
            Assert.NotEqual(OpenResult.Ok, vault.Open(a, keys, Old));
            Assert.True(a.Sealed);
            Assert.Equal(bad, File.ReadAllBytes(path));
        }
        foreach (var length in new[] { 0, 1, 8, 124, 125, 188, good.Length - 16, good.Length - 1 })
        {
            File.WriteAllBytes(path, good.Take(length).ToArray());
            Assert.Equal(OpenResult.Damaged, vault.Open(a, keys, Old));
        }
        var slow = (byte[])good.Clone();
        slow[12] = 0x7F; // 20억 번: 계산하지 않고 거절한다
        File.WriteAllBytes(path, slow);
        Assert.Equal(OpenResult.Damaged, vault.Open(a, keys, Old));
        File.WriteAllBytes(path, good);
        Assert.Equal(OpenResult.Ok, vault.Open(a, keys));
    }

    [Theory]
    [InlineData(LockMode.All)]
    [InlineData(LockMode.Selected)]
    public void LostOrBrokenKeyFile_isRebuiltFromNotes(LockMode mode)
    {
        foreach (var lose in new Action<string>[] { File.Delete, p => File.WriteAllText(p, "깨짐"), p => { var d = File.ReadAllBytes(p); d[20] ^= 1; File.WriteAllBytes(p, d); } })
        {
            root = NewRoot();
            var store = Store();
            var a = Add(store, Body(1));
            if (mode == LockMode.Selected) Add(store, "보통 메모");
            var vault = Open(store);
            vault.Lock(a, vault.Create(Old, mode));
            lose(Path.Combine(root, "lock.key"));

            var again = Open(Store());
            Assert.True(again.KeyFileLost);
            Assert.Equal(mode, again.Mode);
            Assert.Null(again.Unlock("틀린 암호예요"));
            Assert.NotNull(again.Unlock(Old));
            Assert.False(again.KeyFileLost);
            Assert.False(Open(Store()).KeyFileLost);
            Assert.NotNull(Open(Store()).Unlock(Old));
        }
    }

    [Fact]
    public void OneMissingOrDamagedNote_doesNotAffectTheRest()
    {
        var store = Store();
        var notes = Enumerable.Range(0, 3).Select(i => Add(store, Body(i))).ToList();
        var vault = Open(store);
        Assert.Empty(vault.LockEverything(vault.Create(Old, LockMode.All), notes));
        File.Delete(Path.Combine(Notes, notes[0].Id + ".locked"));
        File.WriteAllText(Path.Combine(Notes, notes[1].Id + ".locked"), "깨짐");
        var loaded = Store().LoadAll();
        var again = Open(Store());
        var keys = again.Unlock(Old);
        Assert.Equal(OpenResult.Damaged, again.Open(loaded.Single(n => n.Id == notes[1].Id), keys, Old));
        var last = loaded.Single(n => n.Id == notes[2].Id);
        Assert.Equal(OpenResult.Ok, again.Open(last, keys));
        Assert.Equal(Body(2), last.Text);
    }

    // ── 전체 ──

    [Fact]
    public void AllMode_encryptsEverything_includingTrashLeftoversAndNewNotes()
    {
        var store = Store();
        var notes = new List<Note> { Add(store, Body(0)), Add(store, Body(1)) };
        var gone = Add(store, Body(2));
        store.MoveToTrash(gone);
        File.WriteAllText(Path.Combine(Notes, notes[0].Id + ".md.tmp"), Body(0));          // 저장 중에 꺼졌을 때 남는 파일
        File.WriteAllText(Path.Combine(Notes, notes[1].Id + ".md~RF12ab.TMP"), Body(1));   // 윈도우가 바꿔치기 중에 만드는 파일
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        Assert.Empty(vault.LockEverything(keys, notes));
        NoPlaintext(root);

        // 새 메모는 만들 때부터 .md 를 거치지 않는다
        var seen = new List<string>();
        store.BeforeDisk = seen.Add;
        var fresh = store.Create(Now, keys.Current);
        fresh.Text = Body(3);
        store.Save(fresh);
        Assert.DoesNotContain(seen, s => s.Contains(".md"));
        NoPlaintext(root);

        store.MoveToTrash(fresh);
        Assert.True(File.Exists(Path.Combine(Trash, fresh.Id + ".locked")));
        NoPlaintext(root);
        Assert.Equal(3, fresh.Id.Split('-').Length); // 휴지통에 있는 이름도 다시 쓰지 않는다
        Assert.NotEqual(gone.Id, fresh.Id);
    }

    [Fact]
    public void AllToSelected_unprotectsOnlyChosenNotes()
    {
        var store = Store();
        var notes = Enumerable.Range(0, 3).Select(i => Add(store, Body(i))).ToList();
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        vault.LockEverything(keys, notes);
        Assert.Empty(vault.LockSelected(keys, new[] { notes[1] }));
        Assert.Equal(new[] { true, false, true }, notes.Select(n => n.Encrypted));
        Assert.Equal(LockMode.Selected, Open(Store()).Mode);
        Assert.Equal(Body(1), File.ReadAllText(Path.Combine(Notes, notes[1].Id + ".md")));
        NoPlaintext(root, Secret + "0");
        NoPlaintext(root, Secret + "2");
    }

    [Fact]
    public void TurnOff_restoresPlainFiles_andKeepsKeyWhenOneIsDamaged()
    {
        var store = Store();
        var notes = Enumerable.Range(0, 2).Select(i => Add(store, Body(i))).ToList();
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        vault.LockEverything(keys, notes);
        vault.Close(notes[1]);
        var path = Path.Combine(Notes, notes[1].Id + ".locked");
        var good = File.ReadAllBytes(path);
        File.WriteAllText(path, "깨짐");
        Assert.Single(vault.TurnOff(keys, notes));
        Assert.Equal(LockMode.Selected, Open(Store()).Mode);
        Assert.Equal("깨짐", File.ReadAllText(path));

        File.WriteAllBytes(path, good);
        Assert.Empty(vault.TurnOff(keys, notes));
        Assert.Equal(LockMode.Off, Open(Store()).Mode);
        Assert.Equal(new[] { Body(0), Body(1) }, Store().LoadAll().Select(n => n.Text));
        Assert.Empty(Directory.GetFiles(root, "lock.*"));
    }

    // ── 암호 바꾸기 ──

    [Fact]
    public void ChangePassword_coversNotesAndTrash_andOldPasswordStopsWorking()
    {
        var store = Store();
        var notes = Enumerable.Range(0, 2).Select(i => Add(store, Body(i))).ToList();
        var gone = Add(store, Body(2));
        store.MoveToTrash(gone);
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        vault.LockEverything(keys, notes);
        vault.Close(notes[0]);

        List<string> skipped;
        var fresh = vault.ChangePassword(keys, New, notes, out skipped);
        Assert.Empty(skipped);
        notes[1].Text = Body(9);      // 바꾸는 동안 풀려 있던 메모도 새 암호로 이어서 저장된다
        store.Save(notes[1]);

        var again = Open(Store());
        Assert.Null(again.Unlock(Old));
        var now = again.Unlock(New);
        var loaded = Store().LoadAll();
        Assert.All(loaded, n => Assert.Equal(OpenResult.WrongPassword, again.Open(n, null, Old)));
        Assert.All(loaded, n => Assert.Equal(OpenResult.Ok, again.Open(n, now)));
        Assert.Equal(new[] { Body(0), Body(9) }, loaded.Select(n => n.Text));
        File.Move(Path.Combine(Trash, gone.Id + ".locked"), Path.Combine(Notes, gone.Id + ".locked"));
        var back = Store().LoadAll().Single(n => n.Id == gone.Id);
        Assert.Equal(OpenResult.Ok, again.Open(back, now));
        Assert.Equal(Body(2), back.Text);
        NoPlaintext(root);
    }

    [Fact]
    public void NoteRestoredFromOldBackup_opensWithItsOwnPassword()
    {
        var store = Store();
        var a = Add(store, Body(1));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        vault.Lock(a, keys);
        var backup = File.ReadAllBytes(Path.Combine(Notes, a.Id + ".locked"));
        List<string> skipped;
        var fresh = vault.ChangePassword(keys, New, new[] { a }, out skipped);
        vault.Close(a);
        File.WriteAllBytes(Path.Combine(Notes, a.Id + ".locked"), backup);
        Assert.Equal(OpenResult.WrongPassword, vault.Open(a, fresh, New));
        Assert.Equal(OpenResult.Ok, vault.Open(a, fresh, Old));
        Assert.Equal(Body(1), a.Text);
    }

    // ── 도중에 꺼짐: 디스크를 바꾸는 모든 순간마다 한 번씩 끊어 본다 ──

    sealed class PowerCut : Exception { }

    /// <summary>
    /// prepare 로 폴더를 만들고 work 를 k번째 디스크 작업 직전에 끊는다. 끊긴 폴더를 새로 열어 verify 한다.
    /// 끊기지 않고 끝날 때까지 k 를 늘리므로 모든 순간을 다 지나간다. 몇 군데를 끊었는지 돌려준다.
    /// </summary>
    int CutEverywhere(Action<NoteStore> prepare, Action<NoteStore> work, Action<int> verify)
    {
        for (var k = 0; ; k++)
        {
            root = NewRoot();
            prepare(Store());
            var store = Store();
            var left = k;
            store.BeforeDisk = what => { if (left-- == 0) throw new PowerCut(); };
            var cut = false;
            try { work(store); }
            catch (PowerCut) { cut = true; }
            verify(k);
            if (!cut) return k;
        }
    }

    /// <summary>아무 암호로든 다시 켰을 때 글이 하나도 빠지지 않고 원래대로인지 본다.</summary>
    List<Note> Recover(string password, int count, Func<int, string> text = null)
    {
        var store = Store();
        var vault = Open(store);
        var notes = store.LoadAll();
        if (vault.Mode != LockMode.Off)
        {
            var keys = vault.Unlock(password);
            Assert.NotNull(keys);
            Assert.Empty(vault.Finish(keys, notes));
            foreach (var n in notes) Assert.Equal(OpenResult.Ok, vault.Open(n, keys));
        }
        Assert.Equal(Enumerable.Range(0, count).Select(text ?? Body), notes.Select(n => n.Text));
        Assert.All(notes, n => Assert.False(n.HasPlainCopy));
        return notes;
    }

    [Fact]
    public void PowerCut_whileLockingOneNote()
    {
        var cuts = CutEverywhere(
            s => { Add(s, Body(0)); Add(s, Body(1)); Open(s).Create(Old, LockMode.Selected); },
            s => { var v = Open(s); v.Lock(s.LoadAll()[0], v.Unlock(Old)); },
            k => Recover(Old, 2));
        Assert.True(cuts >= 4, "끊은 곳 " + cuts);
    }

    [Fact]
    public void PowerCut_whileSavingAnOpenLockedNote_keepsOldOrNewText()
    {
        CutEverywhere(
            s => { var v = Open(s); v.Lock(Add(s, Body(0)), v.Create(Old, LockMode.Selected)); },
            s => { var v = Open(s); var n = s.LoadAll()[0]; v.Open(n, v.Unlock(Old)); n.Text = Body(7); s.Save(n); },
            k =>
            {
                var store = Store(); var v = Open(store); var n = store.LoadAll().Single();
                Assert.Equal(OpenResult.Ok, v.Open(n, v.Unlock(Old)));
                Assert.Contains(n.Text, new[] { Body(0), Body(7) });
                NoPlaintext(root);
            });
    }

    [Fact]
    public void PowerCut_whileSwitchingToAll_finishesNextTime()
    {
        var cuts = CutEverywhere(
            s =>
            {
                for (var i = 0; i < 3; i++) Add(s, Body(i));
                s.MoveToTrash(Add(s, Body(8)));
                var v = Open(s); v.Lock(s.LoadAll()[1], v.Create(Old, LockMode.Selected));
            },
            s => { var v = Open(s); v.LockEverything(v.Unlock(Old), s.LoadAll()); },
            k =>
            {
                var all = Open(Store()).Mode == LockMode.All;
                Recover(Old, 3);
                if (all) NoPlaintext(root); // 방식이 바뀐 뒤에 꺼졌다면, 다시 켜서 암호를 넣은 뒤에는 평문이 없다
            });
        Assert.True(cuts >= 12, "끊은 곳 " + cuts);
    }

    [Fact]
    public void PowerCut_whileFinishingAnEarlierCut()
    {
        // 한 번 끊긴 것을 마저 하다가 또 끊겨도 된다
        for (var first = 1; first < 14; first++)
        {
            var at = first;
            CutEverywhere(
                s =>
                {
                    for (var i = 0; i < 3; i++) Add(s, Body(i));
                    var v = Open(s); var keys = v.Create(Old, LockMode.Selected); var left = at;
                    var notes = s.LoadAll();
                    s.BeforeDisk = what => { if (left-- == 0) throw new PowerCut(); };
                    try { v.LockEverything(keys, notes); } catch (PowerCut) { }
                },
                s => { var v = Open(s); v.Finish(v.Unlock(Old), s.LoadAll()); },
                k => { Recover(Old, 3); });
        }
    }

    [Fact]
    public void PowerCut_whileGoingBackToSelectedOrOff()
    {
        foreach (var off in new[] { false, true })
            CutEverywhere(
                s => { var v = Open(s); v.LockEverything(v.Create(Old, LockMode.All), Enumerable.Range(0, 3).Select(i => Add(s, Body(i))).ToList()); },
                s =>
                {
                    var v = Open(s); var keys = v.Unlock(Old); var notes = s.LoadAll();
                    if (off) v.TurnOff(keys, notes); else v.LockSelected(keys, notes.Take(2));
                },
                k => Recover(Old, 3));
    }

    [Theory]
    [InlineData(LockMode.Selected)]
    [InlineData(LockMode.All)]
    public void PowerCut_whileChangingPassword_eitherPasswordRecoversEverything(LockMode mode)
    {
        foreach (var password in new[] { Old, New })
        {
            var both = 0;
            var cuts = CutEverywhere(
                s =>
                {
                    var v = Open(s); var keys = v.Create(Old, mode);
                    var notes = Enumerable.Range(0, 3).Select(i => Add(s, Body(i))).ToList();
                    foreach (var n in notes) v.Lock(n, keys);
                    var gone = Add(s, Body(8)); v.Lock(gone, keys); s.MoveToTrash(gone);
                },
                s => { List<string> skipped; var v = Open(s); v.ChangePassword(v.Unlock(Old), New, new Note[0], out skipped); },
                k =>
                {
                    // 바꾸기 기록이 살아 있을 때는 두 암호가 모두 되고, 시작 전이나 끝난 뒤에는 한쪽만 된다
                    if (!File.Exists(Path.Combine(root, "lock.next")) || IsNewKeyFile())
                    {
                        var works = Open(Store()).Unlock(password) != null;
                        Assert.NotEqual(works, Open(Store()).Unlock(password == Old ? New : Old) != null);
                        if (!works) return;
                    }
                    else both++;
                    Recover(password, 3);
                    Assert.False(File.Exists(Path.Combine(root, "lock.next")));
                    // 휴지통까지 넣은 암호 하나로 맞춰졌다
                    var gone = Directory.GetFiles(Trash, "*.locked").Single();
                    File.Move(gone, Path.Combine(Notes, "zz.locked"));
                    var store = Store(); var v = Open(store); var note = store.LoadAll().Single(n => n.Id == "zz");
                    Assert.Equal(OpenResult.Ok, v.Open(note, v.Unlock(password)));
                    Assert.Equal(Body(8), note.Text);
                    NoPlaintext(root);
                });
            Assert.True(cuts >= 10, "끊은 곳 " + cuts);
            Assert.True(both >= 8, "두 암호가 모두 되는 순간 " + both);
        }
    }

    /// <summary>메모 셋과 휴지통의 하나를 잠그고, 둘째 메모까지 새 암호로 다시 잠근 뒤 꺼진 폴더.</summary>
    void HalfChanged(LockMode mode)
    {
        root = NewRoot();
        var s = Store(); var v = Open(s); var keys = v.Create(Old, mode);
        var notes = Enumerable.Range(0, 3).Select(i => Add(s, Body(i))).ToList();
        foreach (var n in notes) v.Lock(n, keys);
        var gone = Add(s, Body(8)); v.Lock(gone, keys); s.MoveToTrash(gone);
        var left = 2;
        s.BeforeDisk = what => { if (what.StartsWith("write ") && what.Contains(".locked") && left-- == 0) throw new PowerCut(); };
        List<string> skipped;
        Assert.Throws<PowerCut>(() => v.ChangePassword(v.Unlock(Old), New, new Note[0], out skipped));
    }

    string Journal => Path.Combine(root, "lock.next");

    // 기록의 앞 반쪽은 새 암호로, 뒤 반쪽은 옛 암호로 열린다. 반쪽만 깨졌으면 남은 쪽의 암호로 모두 맞춘다
    [Theory]
    [InlineData(LockMode.Selected)]
    [InlineData(LockMode.All)]
    public void HalfOfTheChangeRecordBroken_theOtherPasswordStillFinishesEverything(LockMode mode)
    {
        foreach (var oldHalf in new[] { false, true })
            foreach (var at in new[] { 0, 8, 9, 12, 13, 20, 40, 60, 100, 130, 150, 200 }) // 표시, 종류, 횟수, 소금값, 키, 확인값, 글
            {
                HalfChanged(mode);
                var data = File.ReadAllBytes(Journal);
                data[at + (oldHalf ? data.Length / 2 : 0)] ^= 0xA5;
                File.WriteAllBytes(Journal, data);
                var good = oldHalf ? New : Old;
                Recover(good, 3);
                Assert.False(File.Exists(Journal));
                Assert.Null(Open(Store()).Unlock(good == Old ? New : Old));
                File.Move(Directory.GetFiles(Trash, "*.locked").Single(), Path.Combine(Notes, "zz.locked"));
                Assert.Equal(Body(8), Recover(good, 4, i => Body(i == 3 ? 8 : i))[3].Text);
            }
    }

    // 깨진 쪽의 암호를 넣었거나 기록이 다 깨졌다: lock.key 의 암호면 쪽핀은 열리고, 남은 메모가 있다고 알리며, 하나씩은 제 암호로 열린다
    [Theory]
    [InlineData(LockMode.Selected)]
    [InlineData(LockMode.All)]
    public void ChangeRecordBroken_oldPasswordOpensTheRest_andSaysSo(LockMode mode)
    {
        foreach (var kind in new[] { "old half", "all", "cut", "empty" })
        {
            HalfChanged(mode);
            var data = File.ReadAllBytes(Journal);
            if (kind == "old half") data[data.Length / 2 + 60] ^= 1;
            if (kind == "all") data = new byte[data.Length];
            File.WriteAllBytes(Journal, kind == "cut" ? data.Take(150).ToArray() : kind == "empty" ? new byte[0] : data);

            var store = Store(); var vault = Open(store); var notes = store.LoadAll();
            Assert.Null(vault.Unlock("틀린 암호예요"));
            Assert.Equal(0, vault.OtherPassword);
            var keys = vault.Unlock(Old);
            Assert.NotNull(keys);
            Assert.Equal(2, vault.OtherPassword);
            var results = notes.ToDictionary(n => n, n => vault.Open(n, keys)); // 어느 둘이 먼저 바뀌었는지는 폴더의 순서에 달렸다
            var others = notes.Where(n => results[n] == OpenResult.WrongPassword).ToList();
            var mine = notes.Single(n => results[n] == OpenResult.Ok);
            Assert.Equal(2, others.Count);
            if (kind == "old half")
            {
                Assert.True(File.Exists(Journal));
                Assert.NotNull(vault.Unlock(New, notes)); // 남은 반쪽으로 마저 한다
                Assert.Equal(0, vault.OtherPassword);
                mine.Text = "이어서"; store.Save(mine);
                Recover(New, 3, i => i == notes.IndexOf(mine) ? "이어서" : Body(i));
                continue;
            }
            Assert.All(others, n => Assert.Equal(OpenResult.Ok, vault.Open(n, keys, New)));
            Assert.Equal(Enumerable.Range(0, 3).Select(Body), notes.Select(n => n.Text));
            // 그 상태로 다른 일을 해도 막히지 않는다
            List<string> skipped;
            Assert.NotNull(vault.ChangePassword(keys, "또 다른 암호예요", notes, out skipped));
            Assert.Equal(2, skipped.Count);
            Assert.False(File.Exists(Journal));
        }
    }

    [Fact]
    public void FinishedChangeWithABrokenRecord_opensQuietly()
    {
        foreach (var at in new[] { 0, 13, 60, 221, 234, 300 })
        {
            root = NewRoot();
            var s = Store(); var v = Open(s); var keys = v.Create(Old, LockMode.Selected);
            var note = Add(s, Body(0)); v.Lock(note, keys);
            s.BeforeDisk = what => { if (what == "delete lock.next") throw new PowerCut(); };
            List<string> skipped;
            Assert.Throws<PowerCut>(() => v.ChangePassword(keys, New, new[] { note }, out skipped));
            var data = File.ReadAllBytes(Journal); data[at] ^= 0xA5; File.WriteAllBytes(Journal, data);
            var again = Open(Store());
            Assert.NotNull(again.Unlock(New));
            Assert.Equal(0, again.OtherPassword);
            Assert.False(File.Exists(Journal));
            Recover(New, 1);
        }
    }

    // 바꾸기는 끝났고 기록만 깨진 채 남았다: 옛 암호로 되돌아가면 새 암호가 안 된다
    [Fact]
    public void FinishedChangeWithABrokenRecord_doesNotGoBackToTheOldPassword()
    {
        foreach (var at in new[] { 0, 13, 20, 28, 60, 221, 234 })
        {
            root = NewRoot();
            var s = Store(); var v = Open(s); var keys = v.Create(Old, LockMode.Selected);
            var note = Add(s, Body(0)); v.Lock(note, keys);
            s.BeforeDisk = what => { if (what == "delete lock.next") throw new PowerCut(); };
            List<string> skipped;
            Assert.Throws<PowerCut>(() => v.ChangePassword(keys, New, new[] { note }, out skipped));
            var data = File.ReadAllBytes(Journal); data[at] ^= 0xA5; File.WriteAllBytes(Journal, data);
            Assert.Null(Open(Store()).Unlock(Old));
            Recover(New, 1);
        }
    }

    // ── 켤 때 읽지 못한 메모가 있는 채로 암호를 넣는다 ──

    static FileStream Hold(string path) => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    [Fact]
    public void AnotherFileInUse_theRescuedNoteStillComesUp()
    {
        root = NewRoot();
        var s = Store(); var v = Open(s); var keys = v.Create(Old, LockMode.All);
        var a = Add(s, Body(0)); v.Lock(a, keys);
        var b = Add(s, Body(1));
        File.WriteAllText(Path.Combine(Notes, a.Id + ".md.tmp"), Body(2));
        using (Hold(Path.Combine(Notes, b.Id + ".md")))
        {
            var store = Store(); var vault = Open(store); var unread = new List<string>();
            var notes = store.LoadAll(unread);
            Assert.Equal(new[] { b.Id + ".md" }, unread);
            var ring = vault.Unlock(Old, notes);
            Assert.Empty(vault.Finish(ring, notes));
            Assert.Equal(2, notes.Count);
            Assert.All(notes, n => Assert.Equal(OpenResult.Ok, vault.Open(n, ring)));
            Assert.Equal(new[] { Body(0), Body(2) }, notes.Select(n => n.Text).OrderBy(t => t, StringComparer.Ordinal));
        }
        Assert.Equal(Body(1), File.ReadAllText(Path.Combine(Notes, b.Id + ".md")));
    }

    // 나눈 메모 자신을 읽지 못하면 이름을 알리고, 다시 켜면 보인다. 다른 파일이면 나눈 메모는 바로 보인다
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SplitNote_whileAFileIsInUse(bool itself)
    {
        root = NewRoot();
        var s = Store(); var v = Open(s); var keys = v.Create(Old, LockMode.Selected);
        var a = Add(s, Body(0)); v.Lock(a, keys);
        var b = Add(s, Body(1));
        File.WriteAllText(Path.Combine(Notes, a.Id + ".md"), Body(2)); // 잠긴 것과 다른 글
        var store = Store(); var vault = Open(store); var notes = store.LoadAll();
        var ring = vault.Unlock(Old, notes);
        FileStream held = itself ? null : Hold(Path.Combine(Notes, b.Id + ".md"));
        List<string> failed;
        // 나눈 파일이 생기자마자 다른 프로그램이 그 모양 파일을 잡는다
        store.BeforeDisk = what => { if (itself && held == null && what.StartsWith("move ")) held = Hold(Directory.GetFiles(Notes, "*.json").Single(f => !File.Exists(Path.ChangeExtension(f, ".md")) && !File.Exists(Path.ChangeExtension(f, ".locked")))); };
        try { failed = vault.Finish(ring, notes); }
        finally { held?.Dispose(); }
        Assert.NotNull(held);
        if (itself) { Assert.Contains("다시 켜면", Assert.Single(failed)); Assert.Equal(2, notes.Count); }
        else { Assert.Empty(failed); Assert.Equal(3, notes.Count); }
        Assert.Contains(Body(2), Store().LoadAll().Select(n => n.Text));
    }

    [Fact]
    public void LockedNoteWithACutLook_leavesNoReadableTitle_evenIfItWasInUseAtStart()
    {
        root = NewRoot();
        var s = Store(); var v = Open(s); var keys = v.Create(Old, LockMode.Selected);
        var a = Add(s, Body(0)); v.Lock(a, keys);
        var look = Path.Combine(Notes, a.Id + ".json");
        File.WriteAllText(look, "{\"Title\":\"비밀 제목\",\"X\":5");
        var store = Store();
        using (Hold(look)) Open(store);
        var note = store.LoadAll().Single();
        store.Save(note, false);
        Assert.DoesNotContain(Directory.GetFiles(Notes), f => File.ReadAllText(f).Contains("비밀 제목"));
    }

    // lock.key 의 소금값이 기록의 새 암호 쪽과 같으면 바꾸기는 끝난 것이다
    bool IsNewKeyFile()
    {
        var key = File.ReadAllBytes(Path.Combine(root, "lock.key"));
        var journal = File.ReadAllBytes(Path.Combine(root, "lock.next"));
        return key.Skip(13).Take(16).SequenceEqual(journal.Skip(13).Take(16));
    }

    // ── 도중에 저장 실패(USB 빠짐, 다른 프로그램이 잡고 있음): 앱은 계속 켜져 있다 ──

    [Fact]
    public void DiskError_atAnyStep_losesNothing_inTheRunningApp()
    {
        for (var kind = 0; kind < 4; kind++)
            for (var k = 0; k < 40; k++)
            {
                root = NewRoot();
                var store = Store();
                var vault = Open(store);
                var notes = Enumerable.Range(0, 3).Select(i => Add(store, Body(i))).ToList();
                var keys = vault.Create(Old, LockMode.Selected);
                vault.Lock(notes[0], keys);
                if (kind == 2) foreach (var n in notes) vault.Lock(n, keys);
                var left = k;
                store.BeforeDisk = what => { if (left-- == 0) throw new IOException("가짜 오류"); };
                try
                {
                    if (kind == 0) vault.LockEverything(keys, notes);
                    if (kind == 1) vault.TurnOff(keys, notes);
                    if (kind == 2) { List<string> skipped; keys = vault.ChangePassword(keys, New, notes, out skipped); }
                    if (kind == 3) foreach (var n in notes) vault.Lock(n, keys);
                }
                catch (IOException) { }
                store.BeforeDisk = null;
                foreach (var n in notes) { Assert.False(n.Sealed); n.Text += "\r\n이어 씀"; store.Save(n); }

                Func<int, string> want = i => Body(i) + "\r\n이어 씀";
                var probe = Open(Store());
                var password = probe.Mode == LockMode.Off || probe.Unlock(Old) != null ? Old : New;
                var again = Store().LoadAll();
                if (probe.Mode != LockMode.Off)
                {
                    var ring = Open(Store()).Unlock(password);
                    foreach (var n in again) Assert.Equal(OpenResult.Ok, probe.Open(n, ring, password));
                }
                foreach (var i in Enumerable.Range(0, 3)) Assert.Contains(want(i), again.Select(n => n.Text));
            }
    }

    [Fact]
    public void OpenNote_survivesResumeOfAFailedPasswordChange()
    {
        var store = Store();
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        var notes = Enumerable.Range(0, 3).Select(i => Add(store, Body(i))).ToList();
        foreach (var n in notes) vault.Lock(n, keys);
        var left = 5;
        store.BeforeDisk = what => { if (left-- == 0) throw new IOException("가짜 오류"); };
        List<string> skipped;
        Assert.Throws<IOException>(() => vault.ChangePassword(keys, New, notes, out skipped));
        store.BeforeDisk = null;
        Assert.Throws<IOException>(() => vault.ChangePassword(keys, "또 다른 암호예요", notes, out skipped));
        Assert.Throws<IOException>(() => vault.LockEverything(keys, notes));
        Assert.NotNull(vault.Unlock(New, notes)); // 풀려 있는 메모를 둔 채 새 암호로 마저 바꾼다
        foreach (var n in notes) { n.Text = "이어서 " + n.Text; store.Save(n); }
        Recover(New, 3, i => "이어서 " + Body(i));
    }

    [Fact]
    public void BothFilesWithDifferentText_keepsBoth()
    {
        var store = Store();
        var a = Add(store, Body(0));
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        File.WriteAllText(Path.Combine(Notes, a.Id + ".md"), "백업에서 되돌린 다른 글");
        var again = Open(Store());
        var notes = Store().LoadAll();
        Assert.True(notes.Single().HasPlainCopy);
        Assert.Throws<IOException>(() => Store().MoveToTrash(notes[0]));
        var keys = again.Unlock(Old);
        Assert.Empty(again.Finish(keys, notes));
        Assert.Equal(2, notes.Count);
        Assert.Equal(OpenResult.Ok, again.Open(notes[0], keys));
        Assert.Equal(Body(0), notes[0].Text);
        Assert.Equal("백업에서 되돌린 다른 글", notes[1].Text);
    }

    // ── 같은 이름의 다른 글을 덮지 않는다 ──

    static readonly byte[] NotUtf8 = { 0xB0, 0xA1, 0xB3, 0xAA, 0x0D, 0x0A, 0x31 }; // CP949 로 적은 글

    static readonly byte[] Unreadable = { 0x61, 0xFF, 0xFE, 0x81 }; // 어느 형식으로도 읽을 수 없다

    string PathIn(string dir, string name) => Path.Combine(dir, name);

    [Theory]
    [InlineData(LockMode.Off)]
    [InlineData(LockMode.Selected)]
    public void UnreadableFileBesideLockedNote_isNeverOverwritten(LockMode mode)
    {
        FakeView view;
        Session(LockMode.All, out view);
        var id = view.All[1].Id;
        var plain = PathIn(Notes, id + ".md");
        File.WriteAllBytes(plain, Unreadable);
        view = new FakeView { Store = Store(), Vault = Open(Store()), All = Store().LoadAll(), Keep = () => i => false };
        view.Start().SetMode(mode);
        Assert.Equal(Unreadable, File.ReadAllBytes(plain));
        Assert.Contains("알림 1,0", view.Log); // 이유를 한 번만 알린다
        var left = Store().LoadAll().Single(n => n.Id == id);
        Assert.True(left.Encrypted);
        var vault = Open(Store());
        Assert.Equal(OpenResult.Ok, vault.Open(left, vault.Unlock(Old)));
        Assert.Equal(Body(1), left.Text);
        Assert.Equal(Body(0), File.ReadAllText(PathIn(Notes, view.All[0].Id + ".md"))); // 나머지는 풀린다
    }

    // CP949 메모를 잠그다가 원본을 지우기 직전에 꺼진 경우
    [Theory]
    [InlineData(LockMode.All)]
    [InlineData(LockMode.Selected)]
    public void Cp949OriginalLeftBesideItsLockedCopy_isCleanedUp(LockMode mode)
    {
        var a = Add(Store(), Body(0));
        File.WriteAllBytes(PathIn(Notes, a.Id + ".md"), NotUtf8);
        var store = Store();
        var note = store.LoadAll().Single();
        var vault = Open(store);
        vault.Lock(note, vault.Create(Old, mode));
        File.WriteAllBytes(PathIn(Notes, a.Id + ".md"), NotUtf8);
        var again = Open(Store());
        var notes = Store().LoadAll();
        var keys = again.Unlock(Old);
        Assert.Empty(again.Finish(keys, notes));
        Assert.Empty(Directory.GetFiles(Notes, "*.md"));
        Assert.Equal(OpenResult.Ok, again.Open(notes.Single(), keys));
        Assert.Equal("가나\r\n1", notes[0].Text);
    }

    [Fact]
    public void Cp949FileWithDifferentText_keepsBoth()
    {
        var store = Store();
        var a = Add(store, Body(0));
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        File.WriteAllBytes(PathIn(Notes, a.Id + ".md"), NotUtf8);
        var again = Open(Store());
        var notes = Store().LoadAll();
        var keys = again.Unlock(Old);
        Assert.Empty(again.Finish(keys, notes));
        Assert.Equal(OpenResult.Ok, again.Open(notes[0], keys));
        Assert.Equal(new[] { Body(0), "가나\r\n1" }, notes.Select(n => n.Text));
        Assert.Equal(NotUtf8, File.ReadAllBytes(Directory.GetFiles(Notes, "*.md").Single())); // 옮기기만 하고 바꾸지 않는다
    }

    [Theory]
    [InlineData(".md", false)]
    [InlineData(".md", true)]
    [InlineData(".md.tmp", false)]
    [InlineData(".md.tmp", true)]
    public void Unprotect_refusesWhenAnotherTextAppearedMeanwhile(string extension, bool utf8)
    {
        var store = Store();
        var a = Add(store, Body(0));
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        var other = utf8 ? Encoding.UTF8.GetBytes("백업에서 되돌린 다른 글") : NotUtf8;
        File.WriteAllBytes(PathIn(Notes, a.Id + extension), other); // 켜져 있는 동안 생긴 파일
        Assert.Contains(a.Id + extension, Assert.Throws<IOException>(() => vault.Unprotect(a)).Message);
        Assert.Equal(other, File.ReadAllBytes(PathIn(Notes, a.Id + extension)));
        Assert.True(a.Encrypted && File.Exists(PathIn(Notes, a.Id + ".locked")));
        File.WriteAllText(PathIn(Notes, a.Id + extension), Body(0)); // 같은 글이면 풀린다
        vault.Unprotect(a);
        Assert.Equal(Body(0), File.ReadAllText(PathIn(Notes, a.Id + ".md")));
    }

    [Fact]
    public void DeletingANoteCopiedBackFromTrash_keepsTheOlderTrash()
    {
        var store = Store();
        var a = Add(store, "먼저 지운 글");
        store.MoveToTrash(a);
        File.Copy(PathIn(Trash, a.Id + ".md"), PathIn(Notes, a.Id + ".md"));
        var back = store.LoadAll().Single();
        back.Text = "고친 글";
        store.MoveToTrash(back);
        Assert.Empty(store.LoadAll());
        Assert.Equal(new[] { "고친 글", "먼저 지운 글" }, Directory.GetFiles(Trash, "*.md").Select(f => File.ReadAllText(f)).OrderBy(x => x, StringComparer.Ordinal));
    }

    // ── 짝 없는 임시 파일 ──

    static List<string> Texts(NoteStore store, Vault vault, string password)
    {
        var notes = store.LoadAll();
        var keys = vault.Unlock(password);
        Assert.NotNull(keys);
        vault.Finish(keys, notes);
        foreach (var n in notes) Assert.Equal(OpenResult.Ok, vault.Open(n, keys));
        return notes.Select(n => n.Text).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    [Fact]
    public void LeftoverWithoutItsNote_isLockedNotDeleted()
    {
        var store = Store();
        Add(store, Body(0));
        Directory.CreateDirectory(Trash);
        File.WriteAllText(PathIn(Notes, "20260101-000050.md.tmp"), Body(1));
        File.WriteAllText(PathIn(Notes, "20260101-000050.md~RF12ab.TMP"), Body(2)); // 같은 이름의 다른 글
        File.WriteAllText(PathIn(Notes, "20260101-000051.md.tmp"), "");
        File.WriteAllText(PathIn(Trash, "20260101-000052.md.tmp"), Body(3));
        var vault = Open(store);
        var notes = store.LoadAll();
        var keys = vault.Create(Old, LockMode.All);
        Assert.Equal(3, vault.PlainLeft);
        Assert.Empty(vault.LockEverything(keys, notes));
        Assert.Equal(0, vault.PlainLeft);
        NoPlaintext(root);
        Assert.Equal(3, notes.Count); // 되살린 메모는 창도 뜬다
        Assert.Equal(new[] { Body(0), Body(1), Body(2) }, Texts(Store(), Open(Store()), Old));
        File.Move(PathIn(Trash, "20260101-000052.locked"), PathIn(Notes, "20260101-000052.locked"));
        Assert.Contains(Body(3), Texts(Store(), Open(Store()), Old));
    }

    [Theory]
    [InlineData(LockMode.All)]
    [InlineData(LockMode.Selected)]
    public void CutOffLeftover_isLockedOnce_andNotReportedAgain(LockMode mode)
    {
        var store = Store();
        var notes = new List<Note> { Add(store, Body(0)), Add(store, Body(1)) };
        var vault = Open(store);
        var keys = vault.Create(Old, mode);
        foreach (var n in notes) vault.Lock(n, keys);
        var cut = Encoding.UTF8.GetBytes(Secret + "9 끝");
        File.WriteAllBytes(PathIn(Notes, notes[0].Id + ".md.tmp"), cut.Take(cut.Length - 1).ToArray());
        File.WriteAllBytes(PathIn(Notes, notes[1].Id + ".md.tmp"), new byte[] { 0xEA, 0xB0 }); // 반쪽 글자뿐
        Assert.Empty(vault.Finish(keys, notes));
        Assert.Empty(vault.Finish(keys, notes));
        Assert.Equal(0, vault.PlainLeft);
        NoPlaintext(root);
        Assert.Equal(new[] { Body(0), Body(1), Secret + "9 " }.OrderBy(x => x, StringComparer.Ordinal), Texts(Store(), Open(Store()), Old));
    }

    /// <summary>켜 둔 동안 누가 같은 이름의 .locked 를 넣었을 때. 다른 글, 다른 암호, 깨진 파일 모두 덮지 않는다.</summary>
    [Theory]
    [InlineData("other text")]
    [InlineData("other password")]
    [InlineData("broken")]
    public void Lock_neverOverwritesALockedFilePutThereMeanwhile(string kind)
    {
        var store = Store();
        var note = Add(store, Body(0));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        var outside = MasterKey.Create(kind == "other password" ? New : Old, Fast);
        var mine = kind == "other text" ? keys.Current : outside;
        var key = LockFile.Random(32);
        var put = kind == "broken" ? new byte[] { 1, 2, 3 } : LockFile.Seal(LockFile.Wrap(LockFile.NoteKind, mine, key), key, Encoding.UTF8.GetBytes(Body(5)));
        var locked = PathIn(Notes, note.Id + ".locked");
        File.WriteAllBytes(locked, put);
        Assert.Contains(note.Id + ".locked", Assert.Throws<IOException>(() => vault.Lock(note, keys)).Message);
        Assert.False(note.Encrypted);
        Assert.Equal(put, File.ReadAllBytes(locked));
        Assert.Equal(Body(0), File.ReadAllText(PathIn(Notes, note.Id + ".md")));

        // 다시 켜고 암호를 넣으면 둘로 나뉘고 둘 다 남는다
        var again = Store();
        var notes = again.LoadAll();
        var reopened = Open(again);
        Assert.Empty(reopened.Finish(reopened.Unlock(Old), notes));
        Assert.Equal(put, File.ReadAllBytes(locked));
        Assert.Equal(Body(0), Assert.Single(notes, n => !n.Encrypted).Text);
    }

    [Fact]
    public void Lock_goesOnWhenTheLockedFileAlreadyHoldsTheSameText()
    {
        var store = Store();
        var note = Add(store, Body(0));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        var key = LockFile.Random(32);
        File.WriteAllBytes(PathIn(Notes, note.Id + ".locked"), LockFile.Seal(LockFile.Wrap(LockFile.NoteKind, keys.Current, key), key, Encoding.UTF8.GetBytes(Body(0))));
        vault.Lock(note, keys);
        Assert.True(note.Encrypted);
        NoPlaintext(root);
        Assert.Equal(new[] { Body(0) }, Texts(Store(), Open(Store()), Old));
    }

    [Fact]
    public void Lock_neverOverwritesALockedFileThatAppearsAtTheLastMoment()
    {
        var store = Store();
        var note = Add(store, Body(0));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        var locked = PathIn(Notes, note.Id + ".locked");
        store.BeforeDisk = what => { if (what == "replace " + note.Id + ".locked") File.WriteAllText(locked, "남의 파일"); };
        Assert.ThrowsAny<IOException>(() => vault.Lock(note, keys));
        Assert.Equal("남의 파일", File.ReadAllText(locked));
        Assert.Equal(Body(0), File.ReadAllText(PathIn(Notes, note.Id + ".md")));
    }

    [Theory]
    [InlineData(LockMode.All)]
    [InlineData(LockMode.Selected)]
    public void LeftoverBesideLockedNote_isDeletedOnlyWhenTheTextIsTheSame(LockMode mode)
    {
        var store = Store();
        var notes = new List<Note> { Add(store, Body(0)), Add(store, Body(1)), Add(store, Body(2)) };
        var vault = Open(store);
        var keys = vault.Create(Old, mode);
        foreach (var n in notes) vault.Lock(n, keys);
        File.WriteAllText(PathIn(Notes, notes[0].Id + ".md.tmp"), Body(0));
        File.WriteAllText(PathIn(Notes, notes[0].Id + ".md~RF12ab.TMP"), Body(0).Substring(0, 6)); // 반만 쓴 파일도 다른 글이다
        File.WriteAllText(PathIn(Notes, notes[1].Id + ".md.tmp"), Body(7));
        File.WriteAllBytes(PathIn(Notes, notes[2].Id + ".md.tmp"), NotUtf8);
        Assert.Contains(notes[2].Id + ".md.tmp", Assert.Single(vault.Finish(keys, notes)));
        Assert.Equal(NotUtf8, File.ReadAllBytes(PathIn(Notes, notes[2].Id + ".md.tmp")));
        NoPlaintext(root);
        Assert.Equal(new[] { Body(0).Substring(0, 6), Body(0), Body(1), Body(2), Body(7) }.OrderBy(x => x, StringComparer.Ordinal), Texts(Store(), Open(Store()), Old));
    }

    [Theory]
    [InlineData(".md.tmp", false)]
    [InlineData(".md.tmp", true)]
    [InlineData(".md~RF12ab.TMP", false)]
    [InlineData(".md~RF12ab.TMP", true)]
    public void LeftoverBesidePlainNote_isDeletedOnlyWhenTheTextIsTheSame(string extension, bool same)
    {
        var expected = same ? new[] { Body(0), Body(1) } : new[] { Body(0), Body(1), Body(1) + " 마지막에 친 글" };
        var text = expected.Last();
        // 전체 잠금. 휴지통도 같다
        var store = Store();
        var notes = new List<Note> { Add(store, Body(0)), Add(store, Body(1)) };
        var gone = Add(store, Body(1));
        store.MoveToTrash(gone);
        File.WriteAllText(PathIn(Notes, notes[1].Id + extension), text);
        File.WriteAllText(PathIn(Trash, gone.Id + extension), text);
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        Assert.Empty(vault.LockEverything(keys, notes));
        NoPlaintext(root);
        Assert.Equal(expected.Length, notes.Count);
        Assert.Equal(expected, Texts(Store(), Open(Store()), Old));
        Assert.Equal(same ? 1 : 2, Directory.GetFiles(Trash, "*.locked").Length);

        // 고른 메모 하나 잠그기: 잠그지 않은 메모 옆의 임시 파일은 건드리지 않는다
        root = NewRoot();
        store = Store();
        notes = new List<Note> { Add(store, Body(0)), Add(store, Body(1)) };
        File.WriteAllText(PathIn(Notes, notes[0].Id + extension), "보통 메모 옆");
        File.WriteAllText(PathIn(Notes, notes[1].Id + extension), text);
        vault = Open(store);
        keys = vault.Create(Old, LockMode.Selected);
        vault.Lock(notes[1], keys);
        Assert.Empty(vault.Finish(keys, notes));
        NoPlaintext(Notes, "둘째 줄 1");
        Assert.Equal("보통 메모 옆", File.ReadAllText(PathIn(Notes, notes[0].Id + extension)));
        Assert.Equal(expected, Texts(Store(), Open(Store()), Old));
    }

    [Fact]
    public void LeftoverBesideNoteThatCannotBeOpened_isKept()
    {
        var store = Store();
        var a = Add(store, Body(0));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        vault.Lock(a, keys);
        File.WriteAllText(PathIn(Notes, a.Id + ".locked"), "깨진 파일");
        File.WriteAllText(PathIn(Notes, a.Id + ".md.tmp"), Body(0)); // 읽을 수 있는 글은 이것뿐이다
        var notes = Store().LoadAll();
        Assert.Empty(vault.Finish(keys, notes));
        Assert.Equal(OpenResult.Ok, vault.Open(notes[1], keys));
        Assert.Equal(Body(0), notes[1].Text);
        NoPlaintext(root);
    }

    [Fact]
    public void PowerCut_whileLockingLeftovers_losesNothing()
    {
        var cuts = CutEverywhere(
            s =>
            {
                File.WriteAllText(PathIn(Notes, Add(s, Body(0)).Id + ".md.tmp"), Body(3));
                File.WriteAllText(PathIn(Notes, "20260101-000050.md.tmp"), Body(1));
                File.WriteAllText(PathIn(Notes, "20260101-000050.md~RF12ab.TMP"), Body(2));
                Open(s).Create(Old, LockMode.All);
            },
            s => { var v = Open(s); v.Finish(v.Unlock(Old), s.LoadAll()); },
            k =>
            {
                Assert.Equal(new[] { Body(0), Body(1), Body(2), Body(3) }, Texts(Store(), Open(Store()), Old).Distinct());
                NoPlaintext(root);
            });
        Assert.True(cuts >= 9, "끊은 곳 " + cuts);
    }

    // ── 새는 곳: 창 이름, 목록, 검색 ──

    [Fact]
    public void WindowTitleAndList_neverShowLockedText()
    {
        var store = Store();
        var a = Add(store, Body(0));
        Assert.Contains(Secret, NoteList.WindowTitle(a, Reveal.Plain));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        vault.Lock(a, keys);
        // 풀려 있어도 창 이름과 '고른 메모' 목록에는 나오지 않는다
        Assert.Equal("잠긴 메모", NoteList.WindowTitle(a, Reveal.Plain));
        Assert.Equal("잠긴 메모", NoteList.Title(a, Reveal.Plain));
        Assert.DoesNotContain(Secret, NoteList.Preview(a, Reveal.Plain));
        Assert.False(NoteList.Matches(a, Secret, Reveal.Plain));
        // 전체 잠금에서는 풀려 있는 동안만 목록에 나온다
        Assert.Contains(Secret, NoteList.Title(a, Reveal.All));
        Assert.Equal("잠긴 메모", NoteList.WindowTitle(a, Reveal.Plain));
        vault.Close(a);
        Assert.Equal("잠긴 메모", NoteList.Title(a, Reveal.All));
        Assert.False(NoteList.Matches(a, Secret, Reveal.All));
        a.Meta.Alias = NoteMeta.CleanAlias("  은행\n관련 ");
        Assert.Equal("은행 관련", NoteList.WindowTitle(a, Reveal.Plain));
        Assert.True(NoteList.Matches(a, "은행", Reveal.Plain));
    }

    [Fact]
    public void InterruptedSwitchToAll_hidesRemainingTextUntilThePassword()
    {
        root = NewRoot();
        var store = Store();
        for (var i = 0; i < 4; i++) Add(store, Body(i));
        store.MoveToTrash(Add(store, Body(8)));
        var left = 9;
        var first = Open(store);
        var keys = first.Create(Old, LockMode.Selected);
        store.BeforeDisk = what => { if (left-- == 0) throw new PowerCut(); };
        Assert.Throws<PowerCut>(() => { first.LockEverything(keys, store.LoadAll()); });

        store = Store();
        var view = new FakeView { Store = store, Vault = Open(store), All = store.LoadAll(), Password = null };
        var session = view.Start();
        var plain = view.All.Count(n => !n.Encrypted);
        Assert.InRange(plain, 1, 3);
        void Covered()
        {
            Assert.Equal(Reveal.None, session.Reveal);
            foreach (var n in view.All)
            {
                Assert.DoesNotContain(Secret, NoteList.Title(n, session.Reveal) + NoteList.Preview(n, session.Reveal) + NoteList.WindowTitle(n, session.Reveal));
                Assert.False(NoteList.Matches(n, Secret, session.Reveal)); // 검색으로 글을 알아낼 수도 없다
                Assert.Equal(!n.Encrypted, NoteList.Preview(n, session.Reveal).Contains("이 메모 파일은 아직 암호화되지 않았습니다"));
            }
        }
        Covered();
        Assert.False(session.UnlockAll()); // 암호 취소
        Assert.Contains("메모 " + (plain + 1) + "개", view.Message); // 휴지통까지 센다
        Assert.Contains("아직 암호화되지 않았습니다", view.Message);
        Covered();

        view.Password = Old;
        Assert.True(session.UnlockAll());
        Assert.Equal(Reveal.All, session.Reveal);
        Assert.All(view.All, n => Assert.Contains(Secret, NoteList.Title(n, session.Reveal)));
        NoPlaintext(root);
        session.LockNow();
        Covered();
        Assert.True(session.UnlockAll());
        Assert.DoesNotContain("암호화되지", view.Message); // 다 잠갔으면 말하지 않는다
        session.LockNow();
        StillLocked(view, LockMode.All, 4);
    }

    [Fact]
    public void AutoLockSetting_defaultsAndRejectsOtherValues()
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "settings.json");
        File.WriteAllText(path, "{\"Hotkey\":\"Ctrl+Alt+M\"}");
        Assert.Equal(5, Store().LoadSettings().AutoLockMinutes);
        Assert.False(Store().LoadSettings().HideFromCapture);
        File.WriteAllText(path, "{\"AutoLockMinutes\":9999}");
        Assert.Equal(5, Store().LoadSettings().AutoLockMinutes);
        Assert.Equal(LockMode.Off, Open(Store()).Mode); // 잠금 기본값은 꺼짐
    }

    [Fact]
    public void HalfOfAnEmoji_isStillSavedAndLocked()
    {
        var store = Store();
        var a = Add(store, Body(1));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.Selected);
        vault.Lock(a, keys);
        a.Text = Body(2) + "\uD83D"; // 이모지를 지우다 앞쪽 반만 남은 글
        store.Save(a);
        vault.Close(a);
        Assert.Equal(OpenResult.Ok, vault.Open(a, keys));
        Assert.Equal(Body(2) + "\uFFFD", a.Text); // 보통 메모를 저장할 때와 같다
        NoPlaintext(root);
    }

    [Fact]
    public void LostKeyNotice_saysWhenItGuessedAll()
    {
        var store = Store();
        var vault = Open(store);
        vault.Lock(Add(store, Body(1)), vault.Create(Old, LockMode.Selected));
        File.Delete(Path.Combine(root, "lock.key"));
        Assert.Contains("지금은 전체 잠금으로 보고 있습니다", Open(Store()).LostNotice);
        Add(store, "보통 메모");
        Assert.DoesNotContain("전체 잠금", Open(Store()).LostNotice);
    }

    // ── 방식 바꾸기와 전체 풀기의 순서: 화면 대신 정해 둔 답을 준다 ──

    sealed class FakeView : ILockView
    {
        public NoteStore Store;
        public Vault Vault;
        public string Password = Old, Message;
        public List<string> Log = new List<string>();
        public Func<bool> Confirm = () => true;
        public Func<Func<int, bool>> Keep = () => i => true;
        public Action OnReport = () => { };
        public List<Note> All;
        // 메모 창 흉내: 글을 채우고 비우는 순서가 NoteForm 과 같다
        public readonly Dictionary<Note, string> Box = new Dictionary<Note, string>();
        readonly Dictionary<Note, NoteDraft> drafts = new Dictionary<Note, NoteDraft>();

        public void Show(Note note)
        {
            if (!drafts.ContainsKey(note)) drafts[note] = new NoteDraft(note, n => Shut(n));
            drafts[note].Unload();
            Box[note] = Shut(note) ? "" : note.Text.Replace("\r\n", "\n");
            drafts[note].Load(Box[note]);
        }

        public void ShowAll() { foreach (var n in All) Show(n); }
        public bool Type(Note note, string text) { Box[note] = text; return drafts[note].Take(text); }
        public Func<Note, bool> Shut = n => n.Sealed;
        LockSession running;
        public void Save(Note note) { if (running == null) Store.Save(note); else running.Save(Store, note); }
        public void SaveAll() { foreach (var n in All) Save(n); }
        /// <summary>켤 때처럼 LockSession 을 만들고 창을 채운다.</summary>
        public LockSession Start()
        {
            var session = new LockSession(Vault, this);
            running = session;
            Shut = session.Shut;
            ShowAll();
            return session;
        }

        public List<Note> Notes => All.ToList();
        public void Added(Note note) { All.Add(note); Show(note); }
        public void Seal(Note note)
        {
            if (Shut(note) && !drafts[note].Loaded || !note.Encrypted && Vault.Mode != LockMode.All) return;
            if (drafts[note].Seal(Box[note], () => { Save(note); return true; }, Vault)) Show(note);
        }
        public Keyring AskPassword(string title, string message) { Log.Add("암호"); Message = message; return Password == null ? null : Vault.Unlock(Password, Notes); }
        public Keyring CreatePassword() { Log.Add("새 암호"); return Vault.Create(Old, LockMode.Selected); }
        public bool ConfirmPlain(int notes, int trash) { Log.Add("확인 " + notes + "," + trash); return Confirm(); }
        public Func<int, bool> ChooseKeep(List<string> titles) { Log.Add("고르기 " + string.Join("|", titles)); return Keep(); }
        public void Report(List<string> failed, int stuck) { Log.Add("알림 " + failed.Count + "," + stuck); ShowAll(); OnReport(); }
        public void LockedMeanwhile() => Log.Add("그사이 잠김");
    }

    /// <summary>메모 셋이 모두 잠긴 채로 막 켠 상태.</summary>
    LockSession Session(LockMode mode, out FakeView view)
    {
        root = NewRoot();
        var store = Store();
        var vault = Open(store);
        var notes = Enumerable.Range(0, 3).Select(i => Add(store, Body(i))).ToList();
        var keys = vault.Create(Old, mode);
        foreach (var n in notes) vault.Lock(n, keys);
        store = Store();
        view = new FakeView { Store = store, Vault = Open(store), All = store.LoadAll() };
        return view.Start();
    }

    void StillLocked(FakeView view, LockMode mode, int count = 3)
    {
        Assert.All(view.All, n => Assert.True(n.Sealed));
        Assert.Equal(mode, Open(Store()).Mode);
        NoPlaintext(root);
        Recover(Old, count);
    }

    [Theory]
    [InlineData(LockMode.Selected)]
    [InlineData(LockMode.All)]
    public void TurningOff_opensNothingUntilConfirmed(LockMode from)
    {
        FakeView view;
        var session = Session(from, out view);
        view.Confirm = () => { Assert.All(view.All, n => Assert.True(n.Sealed)); return false; };
        session.SetMode(LockMode.Off);
        Assert.Equal(new[] { "확인 3,0" }, view.Log); // 암호도 묻지 않는다
        StillLocked(view, from);

        view.Confirm = () => true;
        view.Password = null; // 확인은 했지만 암호 창을 취소
        session.SetMode(LockMode.Off);
        StillLocked(view, from);

        view.Password = Old;
        session.SetMode(LockMode.Off);
        Assert.Equal(LockMode.Off, Open(Store()).Mode);
        Assert.Equal(Enumerable.Range(0, 3).Select(Body), Store().LoadAll().Select(n => n.Text));
    }

    [Fact]
    public void TurningOff_warnsAboutLockedTrash()
    {
        FakeView view;
        var session = Session(LockMode.Selected, out view);
        foreach (var n in view.Notes) view.Store.MoveToTrash(n);
        view.All.Clear();
        view.Confirm = () => false;
        session.SetMode(LockMode.Off);
        Assert.Equal(new[] { "확인 0,3" }, view.Log);
        Assert.Equal(LockMode.Selected, Open(Store()).Mode);
    }

    [Fact]
    public void CancelledSwitchToSelected_relocksOnlyWhatItOpened()
    {
        foreach (var atKeep in new[] { true, false })
        {
            FakeView view;
            var session = Session(LockMode.All, out view);
            if (atKeep) view.Keep = () => null;
            else { view.Keep = () => i => false; view.Confirm = () => false; }
            session.SetMode(LockMode.Selected);
            Assert.StartsWith("고르기 " + Secret + "0|", view.Log[1]);
            StillLocked(view, LockMode.All);

            // 이미 풀어 둔 상태였다면 그대로 풀려 있다
            Assert.True(session.UnlockAll());
            session.SetMode(LockMode.Selected);
            Assert.NotNull(session.Ring);
            Assert.All(view.All, n => Assert.False(n.Sealed));
        }
    }

    [Fact]
    public void FailedSwitch_atAnyStep_relocksWhatItOpened()
    {
        foreach (var to in new[] { LockMode.Off, LockMode.Selected, LockMode.All })
            for (var k = 0; k < 25; k++)
            {
                FakeView view;
                var session = Session(to == LockMode.All ? LockMode.Selected : LockMode.All, out view);
                view.Keep = () => i => i == 0;
                var left = k;
                view.Store.BeforeDisk = what => { if (left-- == 0) throw new IOException("가짜 오류"); };
                try { session.SetMode(to); } catch (IOException) { }
                view.Store.BeforeDisk = null;
                if (view.Vault.Mode != LockMode.All)
                {
                    Assert.Null(session.Ring);
                    Assert.All(view.All, n => Assert.True(n.Sealed || !n.Encrypted));
                }
                else if (session.Ring == null) Assert.All(view.All, n => Assert.True(n.Sealed));
                Recover(Old, 3);
            }
    }

    [Fact]
    public void LockedWhileNoticeIsOpen_staysLocked()
    {
        FakeView view;
        var session = Session(LockMode.All, out view);
        view.OnReport = session.LockNow; // 알림 창이 떠 있는 동안 윈도우가 잠긴다
        Assert.False(session.UnlockAll()); // true 면 새 메모를 만들다 키가 없어 오류가 난다
        StillLocked(view, LockMode.All);

        session = Session(LockMode.Selected, out view);
        view.OnReport = session.LockNow;
        session.SetMode(LockMode.All);
        Assert.Null(session.Ring);
        StillLocked(view, LockMode.All);
    }

    [Fact]
    public void FileUsedByAnotherProgram_isNotCalledDamaged()
    {
        FakeView view;
        var session = Session(LockMode.Selected, out view);
        var note = view.All[0];
        var path = Path.Combine(Notes, note.Id + ".locked");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(OpenResult.Unreadable, session.Open(note, null, Old));
        Assert.Equal(OpenResult.Ok, session.Open(note, null, Old));
        view.Vault.Close(note);
        File.WriteAllBytes(path, File.ReadAllBytes(path).Take(100).ToArray());
        Assert.Equal(OpenResult.Damaged, session.Open(note, null, Old));
    }

    [Fact]
    public void TurnOff_saysWhyWhenALockedNoteWasNotRead()
    {
        var store = Store(); var vault = Open(store);
        var notes = Enumerable.Range(0, 2).Select(i => Add(store, Body(i))).ToList();
        var keys = vault.Create(Old, LockMode.Selected);
        foreach (var n in notes) vault.Lock(n, keys);
        Assert.Single(vault.TurnOff(keys, notes.Take(1)));
        Assert.Equal(LockMode.Selected, Open(Store()).Mode);
        Recover(Old, 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LockedWhileAsking_stopsTheSwitch(bool atKeep)
    {
        foreach (var opened in new[] { false, true })
        {
            FakeView view;
            var session = Session(LockMode.All, out view);
            if (opened) Assert.True(session.UnlockAll());
            view.Keep = () => { if (atKeep) session.LockNow(); return i => false; };
            view.Confirm = () => { if (!atKeep) session.LockNow(); return true; };
            session.SetMode(LockMode.Selected);
            Assert.Equal("그사이 잠김", view.Log.Last());
            StillLocked(view, LockMode.All);
        }
    }

    // ── 글을 불러오지 않은 창은 어떤 길로도 저장하지 못한다 ──

    [Fact]
    public void WindowWithoutLoadedText_neverReachesTheNote()
    {
        FakeView view;
        Session(LockMode.All, out view);
        var note = view.All[0];
        Assert.False(view.Type(note, ""));
        Assert.False(view.Type(note, "잠긴 창에 들어온 글"));

        Assert.Equal(OpenResult.Ok, view.Vault.Open(note, view.Vault.Unlock(Old))); // 열었지만 창은 아직 비어 있다
        foreach (var text in new[] { "", "빈 창에 들어온 글" })
        {
            Assert.False(view.Type(note, text));
            view.Store.Save(note);
            Assert.Equal(Body(0), note.Text);
        }
        view.Seal(note);
        Recover(Old, 3);

        view.Vault.Open(note, view.Vault.Unlock(Old));
        view.Show(note);
        Assert.True(view.Type(note, "고친 글")); // 불러온 뒤에는 고칠 수 있고, 모두 지우는 것도 된다
        note.Text = "다른 길로 바뀐 글";
        Assert.False(view.Type(note, "옛 창의 글"));
        view.Show(note);
        Assert.True(view.Type(note, ""));
        view.Seal(note);
        Recover(Old, 3, i => i == 0 ? "" : Body(i));
    }

    [Fact]
    public void WindowThatCannotHoldTheText_doesNotChangeItByItself()
    {
        var note = new Note { Text = "앞\0뒤" };
        var draft = new NoteDraft(note, n => n.Sealed);
        draft.Load("앞"); // 창이 담지 못해 잘린 글
        Assert.False(draft.Take("앞"));
        Assert.Equal("앞\0뒤", note.Text);
    }

    [Theory]
    [InlineData("끄기")]
    [InlineData("끄기, 확인에서 취소")]
    [InlineData("고른 메모, 모두 잠근 채로")]
    [InlineData("고른 메모, 하나만 풀기")]
    [InlineData("고른 메모, 고르기에서 취소")]
    [InlineData("고른 메모, 확인에서 취소")]
    [InlineData("고른 메모, 고르는 중에 윈도우 잠금")]
    [InlineData("고른 메모, 확인 중에 윈도우 잠금")]
    [InlineData("암호 바꾸기")]
    [InlineData("한 메모만 열고 창을 채우기 전에 잠금")]
    public void StartPasswordCancelled_thenAnySetting_keepsAllText(string what)
    {
        FakeView view;
        var session = Session(LockMode.All, out view);
        view.Password = null;
        Assert.False(session.UnlockAll()); // 시작 암호 취소
        view.Password = Old;
        var password = Old;

        view.SaveAll(); // 설정을 바꾸기 전에 늘 모두 저장한다
        if (what.Contains("모두 잠근")) view.Keep = () => i => true;
        else view.Keep = () => i => i != 1;
        if (what.Contains("고르기에서 취소")) view.Keep = () => null;
        if (what.Contains("고르는 중")) view.Keep = () => { session.LockNow(); return i => false; };
        if (what.Contains("확인에서 취소")) view.Confirm = () => false;
        if (what.Contains("확인 중")) view.Confirm = () => { session.LockNow(); return true; };

        if (what.StartsWith("끄기")) session.SetMode(LockMode.Off);
        if (what.StartsWith("고른")) session.SetMode(LockMode.Selected);
        if (what.StartsWith("한 메모")) session.Open(view.All[1], view.Vault.Unlock(Old));
        if (what.StartsWith("암호"))
        {
            List<string> skipped;
            view.Vault.ChangePassword(view.Vault.Unlock(Old, view.Notes), password = New, view.Notes, out skipped);
            Assert.Empty(skipped);
        }

        session.LockNow();  // 지금 잠그기, 자동 잠금, 윈도우 잠금, 절전
        view.SaveAll();     // 종료, 윈도우 종료
        Recover(password, 3);
    }

    // ── 확인 창을 띄워 둔 사이 자동 잠금이 도는 경우 ──

    [Theory]
    [InlineData(LockMode.Off, true, true)]
    [InlineData(LockMode.Off, true, false)]
    [InlineData(LockMode.Off, false, true)]
    [InlineData(LockMode.Off, false, false)]
    [InlineData(LockMode.Selected, true, true)]
    [InlineData(LockMode.Selected, true, false)]
    [InlineData(LockMode.Selected, false, true)]
    [InlineData(LockMode.Selected, false, false)]
    public void AutoLockWhileConfirming_keepsAllText(LockMode mode, bool cancelledAtStart, bool yes)
    {
        FakeView view;
        var session = Session(LockMode.All, out view);
        if (cancelledAtStart) { view.Password = null; Assert.False(session.UnlockAll()); view.Password = Old; }
        else { Assert.True(session.UnlockAll()); session.LockNow(); }
        view.SaveAll();
        view.Keep = () => i => false;
        view.Confirm = () => { session.LockNow(); view.SaveAll(); return yes; };
        session.SetMode(mode);
        session.LockNow();
        view.SaveAll();
        Assert.Equal(mode == LockMode.Off && yes ? LockMode.Off : LockMode.All, Open(Store()).Mode); // 끌 때는 확인이 암호보다 먼저다
        Recover(Old, 3);
    }

    // ── 잠긴 파일은 새 파일에 같은 글이 있을 때만 지운다 ──

    [Theory]
    [InlineData("")]
    [InlineData("다른 글")]
    public void Unprotect_keepsLockedFile_whenTheNewFileDiffers(string written)
    {
        var store = Store();
        var a = Add(store, Body(0));
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        var before = File.ReadAllBytes(PathIn(Notes, a.Id + ".locked"));
        // 임시 파일을 확인한 뒤, 바꿔 넣기 직전에 내용이 바뀐 것을 흉내 낸다
        store.BeforeDisk = what => { if (what == "replace " + a.Id + ".md") File.WriteAllText(PathIn(Notes, a.Id + ".md.tmp"), written); };
        Assert.Contains(a.Id + ".locked", Assert.Throws<IOException>(() => vault.Unprotect(a)).Message);
        Assert.Equal(before, File.ReadAllBytes(PathIn(Notes, a.Id + ".locked")));
        Recover(Old, 1);
    }

    [Fact]
    public void Unprotect_keepsLockedFile_whenMemoryOrNoteIsEmptyOrDiffers()
    {
        var store = Store();
        var a = Add(store, Body(0));
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        var before = File.ReadAllBytes(PathIn(Notes, a.Id + ".locked"));
        a.Text = ""; // 메모리의 글이 지워진 경우
        Assert.Contains("메모가 비어", Assert.Throws<IOException>(() => vault.Unprotect(a)).Message);
        a.Text = a.SavedText = "디스크와 다른 글";
        Assert.Throws<IOException>(() => vault.Unprotect(a));
        Assert.Equal(before, File.ReadAllBytes(PathIn(Notes, a.Id + ".locked")));
        Assert.False(File.Exists(PathIn(Notes, a.Id + ".md")));
        Recover(Old, 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TurnOff_releasesNoteThatIsEmptyInsideTheLockedFile(bool lockedFromStart)
    {
        var store = Store();
        var full = Add(store, Body(0));
        var vault = Open(store);
        Note empty;
        if (lockedFromStart)
        {
            vault.LockEverything(vault.Create(Old, LockMode.All), new List<Note> { full });
            empty = store.Create(DateTime.Now, vault.Unlock(Old).Current);
        }
        else
        {
            empty = Add(store, "");
            Assert.Empty(vault.LockEverything(vault.Create(Old, LockMode.All), new List<Note> { full, empty }));
        }
        store = Store(); // 다시 켠 뒤 끈다
        vault = Open(store);
        Assert.Empty(vault.TurnOff(vault.Unlock(Old), store.LoadAll()));
        Assert.Equal(LockMode.Off, Open(Store()).Mode);
        Assert.Empty(Directory.GetFiles(root, "*.locked", SearchOption.AllDirectories));
        Assert.Equal(0, new FileInfo(PathIn(Notes, empty.Id + ".md")).Length);
        Assert.Equal(Body(0), File.ReadAllText(PathIn(Notes, full.Id + ".md")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TurnOff_keepsLockedFile_whenANoteWithTextWentEmpty(bool saved)
    {
        var store = Store();
        var a = Add(store, Body(0));
        var b = Add(store, Body(1));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        vault.LockEverything(keys, new List<Note> { a, b });
        var before = File.ReadAllBytes(PathIn(Notes, a.Id + ".locked"));
        a.Text = "";
        if (saved) a.SavedText = ""; // 저장된 줄로 아는 경우
        var failed = vault.TurnOff(keys, new List<Note> { a, b });
        Assert.Contains(a.Id + ".locked", Assert.Single(failed));
        Assert.Equal(before, File.ReadAllBytes(PathIn(Notes, a.Id + ".locked")));
        Assert.False(File.Exists(PathIn(Notes, a.Id + ".md")));
        Assert.True(File.Exists(PathIn(root, "lock.key")));
        Recover(Old, 2);
    }

    [Fact]
    public void Unprotect_emptyNote_keepsTextInFilesBeside()
    {
        var store = Store();
        var a = Add(store, "");
        var vault = Open(store);
        vault.Lock(a, vault.Create(Old, LockMode.Selected));
        foreach (var extension in new[] { ".md", ".md.tmp" })
        {
            var beside = PathIn(Notes, a.Id + extension);
            File.WriteAllText(beside, "옆에 있던 글");
            Assert.Throws<IOException>(() => vault.Unprotect(a));
            Assert.Equal("옆에 있던 글", File.ReadAllText(beside));
            Assert.True(File.Exists(PathIn(Notes, a.Id + ".locked")));
            File.Delete(beside);
        }
    }

    // ── 끊긴 전체 잠금: 아직 암호화하지 못한 메모의 창 ──

    /// <summary>메모 하나만 잠그고 꺼진 뒤 다시 켠 상태.</summary>
    LockSession Interrupted(out FakeView view, out Dictionary<string, byte[]> plain)
    {
        root = NewRoot();
        var store = Store();
        for (var i = 0; i < 3; i++) Add(store, Body(i));
        var vault = Open(store);
        var keys = vault.Create(Old, LockMode.All);
        vault.Lock(store.LoadAll()[0], keys);
        plain = Directory.GetFiles(Notes, "*.md").ToDictionary(f => f, File.ReadAllBytes);
        Assert.Equal(2, plain.Count);
        store = Store();
        view = new FakeView { Store = store, Vault = Open(store), All = store.LoadAll() };
        return view.Start();
    }

    [Fact]
    public void CoveredWindow_cancelRaiseCancelQuit_leavesFilesAlone()
    {
        FakeView view; Dictionary<string, byte[]> plain;
        var session = Interrupted(out view, out plain);
        var disk = new List<string>();
        view.Store.BeforeDisk = disk.Add;
        void Covered()
        {
            foreach (var n in view.All)
            {
                Assert.Equal("", view.Box[n]);
                Assert.False(view.Type(n, ""));
                Assert.False(view.Type(n, "가려진 창에 들어온 글"));
                view.Show(n);
            }
            view.SaveAll();
            Assert.DoesNotContain(disk, d => !d.Contains(".json"));
            foreach (var f in plain) Assert.Equal(f.Value, File.ReadAllBytes(f.Key));
        }
        Covered();
        view.Password = null;
        Assert.False(session.UnlockAll()); // 시작 암호 취소
        Covered();
        foreach (var n in view.All) { n.Meta.Hidden = false; view.Save(n); } // 목록에서 눌러 앞으로 가져오기
        Assert.False(session.UnlockAll()); // 가려진 창을 눌렀다가 다시 취소
        Covered();
        session.LockNow();
        Covered();
        view.SaveAll(); // 종료

        // 가려진 동안에는 지워진 파일을 다시 만들지도 않는다
        var gone = plain.Keys.First();
        File.Delete(gone);
        view.SaveAll();
        Assert.False(File.Exists(gone));
        File.WriteAllBytes(gone, plain[gone]);
        Recover(Old, 3);
        NoPlaintext(root);
    }

    [Fact]
    public void CoveredWindow_password_finishesAndShowsText()
    {
        FakeView view; Dictionary<string, byte[]> plain;
        var session = Interrupted(out view, out plain);
        Assert.True(session.UnlockAll());
        Assert.All(view.All, n => Assert.True(n.Encrypted && view.Box[n].Contains(Secret)));
        Assert.True(view.Type(view.All[1], view.Box[view.All[1]] + "!"));
        session.LockNow();
        NoPlaintext(root);
        Recover(Old, 3, i => i == 1 ? Body(1) + "!" : Body(i));
    }

    [Fact]
    public void CoveredWindow_whenLockingFails_keepsPlainFile_andCoversAgain()
    {
        FakeView view; Dictionary<string, byte[]> plain;
        var session = Interrupted(out view, out plain);
        var broken = view.All[1];
        var path = PathIn(Notes, broken.Id + ".md");
        view.Store.BeforeDisk = what => { if (what.Contains(broken.Id + ".locked")) throw new IOException("디스크 오류"); };
        Assert.True(session.UnlockAll());
        Assert.Contains("알림 1,0", view.Log);
        Assert.Equal(plain[path], File.ReadAllBytes(path));
        Assert.False(File.Exists(PathIn(Notes, broken.Id + ".locked")));
        Assert.True(view.Type(broken, "고친 글")); // 암호를 넣었으므로 보고 고칠 수 있다
        session.LockNow(); // 고친 글을 저장한 뒤에 가린다
        Assert.Equal("고친 글", File.ReadAllText(path));
        Assert.Equal("", view.Box[broken]);
        Assert.False(view.Type(broken, ""));
        view.SaveAll();
        Assert.Equal("고친 글", File.ReadAllText(path));
        view.Store.BeforeDisk = null;
        Assert.True(session.UnlockAll());
        NoPlaintext(root, "고친 글");
        Recover(Old, 3, i => i == 1 ? "고친 글" : Body(i));
    }

    [Fact]
    public void OnlyNoteDraft_writesWindowTextIntoNotes()
    {
        // 창 코드가 메모의 글을 직접 바꾸면 위 규칙을 지나치게 된다
        var files = Directory.GetFiles(Path.Combine(SourceDir(), "../../src/JjokPin"), "*.cs");
        Assert.Contains(files, f => Path.GetFileName(f) == "NoteForm.cs");
        foreach (var f in files)
            Assert.False(System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\bnote\.Text\s*[+]?=(?!=)", System.Text.RegularExpressions.RegexOptions.IgnoreCase), f);
    }

    static string SourceDir([CallerFilePath] string path = "") => Path.GetDirectoryName(path);
}

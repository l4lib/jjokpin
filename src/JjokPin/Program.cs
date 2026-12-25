using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            // 같은 폴더의 쪽핀은 한 번만 실행. 폴더가 다르면 데이터도 다르므로 따로 실행된다
            var key = "JjokPin-" + Hash(exeDir.ToUpperInvariant());
            bool first;
            using (var mutex = new Mutex(true, key + "-mutex", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, key + "-show"))
            {
                if (!first) { show.Set(); return; }

                if (LooksTemporary(exeDir) && MessageBox.Show(
                        "압축 파일 안에서 바로 실행한 것 같습니다.\n이대로 쓰면 메모가 임시 폴더에 저장되어 사라질 수 있습니다.\n\n" +
                        "압축을 먼저 풀고 실행해 주세요. 그래도 계속할까요?",
                        "쪽핀", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;

                var store = new NoteStore(Path.Combine(exeDir, "JjokPinData"));
                try { store.EnsureWritable(); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    MessageBox.Show((NoteStore.DiskFull(e)
                            ? "디스크에 남은 공간이 없어 쪽핀을 켤 수 없습니다.\n공간을 비운 뒤 다시 켜 주세요. 저장된 메모는 그대로 있습니다.\n\n"
                            : "이 폴더에는 저장할 수 없습니다.\nJjokPin.exe 를 문서 폴더처럼 쓸 수 있는 곳으로 옮겨 주세요.\n\n") + e.Message,
                        "쪽핀", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                Application.ThreadException += (s, e) =>
                    MessageBox.Show("오류가 났습니다. 쓰던 글은 창에 남아 있으니 복사해 두세요.\n\n" + e.Exception.Message,
                        "쪽핀", MessageBoxButtons.OK, MessageBoxIcon.Warning);

                try
                {
                    using (var app = new TrayApp(store, show))
                        Application.Run(app);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    MessageBox.Show("메모를 읽지 못했습니다.\n\n" + e.Message, "쪽핀", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        static bool LooksTemporary(string dir)
        {
            var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(dir).StartsWith(temp, StringComparison.OrdinalIgnoreCase);
        }

        static string Hash(string s)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s)), 0, 8).Replace("-", "");
        }
    }
}

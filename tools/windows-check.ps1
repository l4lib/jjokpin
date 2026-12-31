# 창 시험을 하나씩 돌리고 결과를 out 폴더에 적는다. 멈추면 그때 화면을 찍고 끈다. 진짜 윈도우용(.github/workflows/windows.yml)
param([string[]] $Parts, [string] $Label)
$exe = (Resolve-Path 'tests/WindowCheck/bin/Release/net48/WindowCheck.exe').Path
New-Item -ItemType Directory -Force out/screens | Out-Null
$bad = 0
$rows = @()
foreach ($part in $Parts) {
    $log = "out/$part.txt"
    $list = if ($part -in 'shots', 'small', 'space', 'box') { $part, 'out/screens' } else { , $part }
    $run = Start-Process $exe -ArgumentList $list -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "out/$part-error.txt"
    $null = $run.Handle # 이것을 읽어 두어야 끝난 뒤 ExitCode 가 남는다
    if ($run.WaitForExit(240000)) {
        $run.WaitForExit() # 적던 글이 파일에 다 들어갈 때까지
        Start-Sleep -Milliseconds 300
        $end = "failed $($run.ExitCode)"
    }
    else {
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $area = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $shot = New-Object System.Drawing.Bitmap $area.Width, $area.Height
        [System.Drawing.Graphics]::FromImage($shot).CopyFromScreen(0, 0, 0, 0, $area.Size)
        $shot.Save("$PWD/out/$part-stopped.png")
        $run.Kill()
        $run.WaitForExit()
        $end = 'stopped after 240 s'
    }
    if ($end -ne 'failed 0') { $bad++ }
    Write-Host "== $Label $part`: $end"
    Get-Content $log, "out/$part-error.txt" -Encoding utf8 | Write-Host
    $rows += "| $part | $end |"
}
if ($env:GITHUB_STEP_SUMMARY) {
    $facts = if (Test-Path out/shots.txt) { Get-Content out/shots.txt -Encoding utf8 | Where-Object { $_ -match '^\W*(windows|language|Malgun|FAIL|PASS ask-.*question)' } | ForEach-Object { "- $_" } }
    @("## $Label", '') + $facts + @('', '| part | result |', '|---|---|') + $rows | Add-Content $env:GITHUB_STEP_SUMMARY -Encoding utf8
}
exit $bad

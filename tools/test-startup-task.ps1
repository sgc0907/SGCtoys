# 로그온 작업이 SGCtoys를 실제로 켜는지 시험: 끄고 → 작업 실행 → 프로세스 확인
Get-Process SGCtoys -ErrorAction SilentlyContinue | Stop-Process
Start-Sleep -Seconds 1
"before: " + [bool](Get-Process SGCtoys -ErrorAction SilentlyContinue)
Start-ScheduledTask -TaskName 'SGCtoys'
Start-Sleep -Seconds 3
$p = Get-Process SGCtoys -ErrorAction SilentlyContinue
"after task run: " + ($(if ($p) { 'running pid ' + $p.Id + ' ' + $p.StartTime } else { 'NOT RUNNING' }))
"last result: " + (Get-ScheduledTaskInfo -TaskName 'SGCtoys').LastTaskResult

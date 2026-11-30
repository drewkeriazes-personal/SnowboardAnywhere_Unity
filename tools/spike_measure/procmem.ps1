# U-14 (FEAT-406): memory of a process tree, as one JSON line: private bytes and working set (Get-Process) and GPU
# dedicated and shared memory (the "GPU Process Memory" counters, Windows 10 1709 and later; English counter names).
# The tree: -Root <pid> and its descendants, or every process whose command line contains -Match (a Chrome profile dir).
param([int]$Root = 0, [string]$Match = '')
$all = Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CommandLine
if ($Match) { $ids = @($all | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($Match) } | ForEach-Object { [int]$_.ProcessId }) }
else {
  $ids = @($Root)
  do { $n = $ids.Count; $ids = @($ids + ($all | Where-Object { $ids -contains $_.ParentProcessId -and $ids -notcontains $_.ProcessId } | ForEach-Object { [int]$_.ProcessId })) } while ($ids.Count -gt $n)
}
$procs = @(Get-Process -Id $ids -ErrorAction SilentlyContinue)
$ded = 0; $sh = 0
$re = '^pid_(\d+)_'
foreach ($c in (Get-Counter '\GPU Process Memory(*)\Dedicated Usage', '\GPU Process Memory(*)\Shared Usage' -ErrorAction SilentlyContinue).CounterSamples) {
  if ($c.InstanceName -match $re -and $ids -contains [int]$Matches[1]) { if ($c.Path -like '*dedicated usage') { $ded += $c.CookedValue } else { $sh += $c.CookedValue } }
}
$mb = 1048576
[pscustomobject]@{ pids = $procs.Count; privateMB = [math]::Round(($procs | Measure-Object PrivateMemorySize64 -Sum).Sum / $mb, 1); workingSetMB = [math]::Round(($procs | Measure-Object WorkingSet64 -Sum).Sum / $mb, 1); gpuDedicatedMB = [math]::Round($ded / $mb, 1); gpuSharedMB = [math]::Round($sh / $mb, 1) } | ConvertTo-Json -Compress

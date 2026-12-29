# What a person being helped sees when the sharing program is replaced

An update stops the sharing program, puts in the new one and starts it. This test shows that the person's session carries on, over another volunteer: nothing is lost, nothing comes out of order, and nothing arrives for 9 to 13 seconds (five rounds of each case on 9 Dec 2026, with Snowflake v2.15.4). The app's words about it rest on this. Run it when the Snowflake version changes.

It runs the Tor Project's own client and server code against the shipped `sgc-snowflake.exe`, all on 127.0.0.1 and never elevated, in four cases: started again at once, after 10 s, not at all with another volunteer there, and paused with another volunteer there (`-only paused` runs that one alone).

It does not show how long a whole update takes, how long the real broker needs to find another volunteer, or what a person's apps do meanwhile.

The Snowflake modules come from the Go module proxy, checked against `go.sum` and Go's checksum database. The toolchain is the pinned one `snowflake\build.ps1` leaves in `.build\snowflake`. From the repository folder:

```powershell
$env:GOTOOLCHAIN = 'local'; $env:GOFLAGS = '-mod=readonly'; $env:CGO_ENABLED = '0'
$env:GOMODCACHE = "$PWD\.build\handover\mod"; $env:GOCACHE = "$PWD\.build\handover\cache"
Push-Location tests\snowflake-handover
& ..\..\.build\snowflake\go\go\bin\go.exe build -o ..\..\.build\handover\handover.exe .
Pop-Location
.build\handover\handover.exe -exe snowflake\sgc-snowflake.exe -out .build\handover\results -runs 5
```

It prints one `RESULT` line per case and writes `results.tsv` and every log to the results folder. The logs hold this PC's network addresses, so they stay on this PC.

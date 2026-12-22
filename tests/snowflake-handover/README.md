# What a person sees when Update Snowflake runs

Update Snowflake stops the sharing program, swaps it for the new one and starts it again. This test checks what that does to a person who is using it at that moment. Before it, the app said they "reconnect", and nobody had checked.

## What it runs

Everything runs on this PC, on 127.0.0.1, as the signed-in user, never elevated:

- **The person:** the real Snowflake client code (`client/lib`, Snowflake v2.15.5, the version the program is built from). It sends a numbered record every 50 ms and reads each one back.
- **The bridge:** the real Snowflake server code (`server/lib`, v2.15.5), which sends back everything it gets.
- **The volunteer:** the shipped `snowflake\sgc-snowflake.exe`, in its local test mode (`TestRun=1`, as the soak test uses), stopped the way Windows stops the service.
- **A stand-in broker and STUN:** the broker matches a person to whichever program is asking for people, over the same messages the real broker uses.

Each round has four cases:

1. The program is stopped and started again at once, as an update does.
2. It is stopped and started again 10 s later.
3. A second copy of the program is running, as another volunteer would be, and this one is not started again.
4. The same, but this one is paused, as the Pause button does: the program stays up and its proxy stops (`-only paused` runs this case alone).

For each case it records whether the person's session carried on, the longest time nothing came back, whether any record went missing or out of order, and how long the stop took.

## What it found (9 Dec 2026, five rounds of each case, with v2.15.4)

In every case the person's session carried on. Nothing was lost and nothing arrived out of order. Nothing came back for 12 s when the program was started again at once. The gap was 13 s when it was started again 10 s later. It was 9.3 s when another volunteer took over, after a stop or a pause. Then the stream carried on as before. The five rounds of each case agreed to within 0.2 s. The pause comes from the client's own timers, not from this PC. The person's own Snowflake does this. It keeps one session to the bridge across any number of volunteers. When one goes, it asks the broker for another. This is the client's Turbo Tunnel design, in the `client/lib` code this test runs. So the app now says that anyone being helped "moves to another volunteer's computer after a short pause". Its Learn more says they were moved to another volunteer's computer.

## What it does not show

- **How long the update takes.** That is the stop, the swap, the start, and the wait for the program's page, all under the real service manager. The test times only the program's own stop (about 2 to 3 s here). So the app no longer says "under a minute".
- **The real network.** Here the broker answers at once and nothing crosses the internet. Out there the pause also includes the real broker finding another volunteer.
- **What the person's apps do during the pause.** Tor's own connection to the bridge travels inside the session, so it stays open. A page that waits longer than its own time limit may still give up.

## Running it again

The Snowflake modules come from the Go module proxy, checked against `go.sum` and Go's checksum database. The toolchain is the pinned one `snowflake\build.ps1` leaves in `.build\snowflake`. From the repository folder, in PowerShell:

```powershell
$env:GOTOOLCHAIN = 'local'; $env:GOFLAGS = '-mod=readonly'; $env:CGO_ENABLED = '0'
$env:GOMODCACHE = "$PWD\.build\handover\mod"; $env:GOCACHE = "$PWD\.build\handover\cache"
Push-Location tests\snowflake-handover
& ..\..\.build\snowflake\go\go\bin\go.exe build -o ..\..\.build\handover\handover.exe .
Pop-Location
.build\handover\handover.exe -exe snowflake\sgc-snowflake.exe -out .build\handover\results -runs 5
```

It prints one `RESULT` line per case and writes `results.tsv` and every log to the results folder. The logs hold this PC's network addresses, so they stay on this PC.

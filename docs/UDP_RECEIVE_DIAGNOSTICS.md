# Optional Windows network counter snapshots

These snapshots can add context to a board run without changing the app. They
cannot locate a specific missing ENF packet. Run them on the acquisition PC
immediately before START and after STOP, with the same network adapter and no
reboot or adapter reset between snapshots. Keep the app's full run report.
Adapter and system statistics include unrelated traffic and use different
boundaries from the app's START/STOP window; a positive delta is a lead, not
proof of ENF loss. A zero delta does not prove the NIC, driver, OS socket, link,
or board delivered every packet. The app's socket `rcvbuf` read-back is not a
drop counter, and `qdrop` only covers rejection *after* a socket read.

In Windows PowerShell, list adapters, then select the exact name of the wired
interface connected to the board. The examples below show the procedure; replace
the name and verify that it resolves to exactly one adapter. `Get-NetAdapter`
and `Get-NetAdapterStatistics` require Windows' NetAdapter module and may need
appropriate permissions. Do not change adapter settings during the comparison.

```powershell
Get-NetAdapter | Format-Table Name, InterfaceDescription, ifIndex, Status, LinkSpeed
$nic = 'EXACT ADAPTER NAME'
Get-NetAdapter -Name $nic | Format-List Name, InterfaceDescription, ifIndex, MacAddress, Status, LinkSpeed
```

Before starting the capture, record the output of both commands:

```powershell
Get-Date -Format o
Get-NetAdapterStatistics -Name $nic | Format-List *
netstat -s -p udp
```

After the app has stopped and logged its final report, repeat the same three
commands. Compare the same adapter's received-discard and receive-error fields
if present, and the system-wide UDP receive errors if shown by `netstat`.
Counter names and output language vary by Windows/driver, and some adapters do
not expose useful counts. A decrease or an adapter identity change makes the
delta invalid; do not interpret wrap/reset as zero loss. These counters may not
account for socket-buffer drops or hardware/link loss, and UDP statistics are
not per application or per socket. A separate capture point with its own
capture-drop statistics can provide another observation, but packet capture
itself may drop packets and adds load; comparing capture and app results still
requires matching SID, sequence arithmetic and time windows.

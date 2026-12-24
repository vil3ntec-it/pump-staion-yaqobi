# Hardware and operating envelope

|Item|Observed|
|---|---|
|OS|Windows 10 Pro x64, build 19045|
|CPU|Intel Core i7-7500U, two cores, four logical processors|
|Memory|16 GB installed class, 16,658,772 KiB reported|
|Disk|Toshiba THNSN5512GPU7 512 GB SSD, test data on D|
|Toolchain|.NET SDK 8.0.428, EF Core SQLite 8.0.11, Node 24.18.0 with SQLite 3.53.1 for separate SQL probes, local PostgreSQL 17.12|
|Memory samples|50M SQL generator peaked at 131.344 MiB. The 10 GB ledger process peaked at 112,873,472 bytes. The 300k debtor payment run peaked at 119,975,936 bytes.|

The measurements are process working sets. They exclude other applications, filesystem cache, server processes and the complete rendered desktop. Periodic RSS and process CPU time are in [the machine-readable results](tools/scale-audit/results.json). Background tests overlapped. Full-system memory pressure, sustained thermal throttling and multi-day memory leak behavior are NOT TESTED.

## Procurement guidance

- **4 GB RAM, HDD or Windows 11 — NOT TESTED.** The local desktop is not certified for these configurations. A small command-line working set does not prove a large history view can open on a 4 GB PC.
- **ESTIMATED pilot floor** for ordinary ledgers is a 64-bit Windows PC with two cores, 8 GB RAM and SSD. Confirm against the attached local tests before procurement. No 8 GB measurement is claimed.
- **ESTIMATED preferred** for busy stations is four cores, 16 GB or more, SSD with capacity for full snapshots, temporary restores and ample free space. A 512 GB system disk may still be insufficient with multiple stations or attachment-heavy retention. Plan from the actual backup sizes. Allow for power protection and a separate backup device.
- Before deployment repeat the local suite on real 4 GB and 8 GB hardware, HDD and SSD, with normal operator applications open. Test cold startup, first search, large debtor history, monthly PDF, backup while writing, outage replay and low-space alerts. Record maximum input delay, pages read, peak committed memory, paging and recovery time. Recheck after upgrading or changing antivirus policy.

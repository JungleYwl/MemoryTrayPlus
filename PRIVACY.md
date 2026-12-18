# Privacy policy

MemoryTray Plus runs locally. It has no analytics, advertising, crash upload or account service. The app does not send process lists, paths, usage readings or game profiles to the maintainer, GitHub or SignPath.

The monitor reads Windows resource counters, running processes, window and file information, network statistics and available sensors. Cleanup checks process identity and can request that selected apps exit or stop selected background tasks after confirmation.

Network latency checks send ICMP echo requests to the default gateway or the target you configure. A hostname may require DNS resolution. The destination and network operators may see the source address and timing. Windows may perform its own security or certificate checks.

## Local data and removal

The current user's `%LOCALAPPDATA%\MemoryTrayPlus\` directory can contain settings, ping target, app names, paths, readings, alerts and per-game selections and peaks. Files include settings.json, history.txt, events.txt and games-clean.json. Large history and event logs are trimmed on subsequent writes. Settings and profiles persist across upgrades.

To remove local data, disable start at login to clear the app's Windows Run entry, exit from the tray, then delete the data folder and EXE. Review screenshots and logs for sensitive details before sharing them in a public issue.

[Project contact](https://github.com/JungleYwl/MemoryTrayPlus/discussions)

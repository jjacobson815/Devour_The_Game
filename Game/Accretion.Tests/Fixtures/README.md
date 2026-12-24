# Session compatibility fixtures

These contain fictional deterministic game data, not a player's save. The two v2
files were emitted by the unchanged v2 SaveCodec at commit 027c985 (host seed
12345, Kerr Vortex, nine ticks), in both Debug JSON and Release envelope modes.
The v1 JSON fixture uses that same state with the documented historical fields
(`seed`, no respawns_left or consumed_bitsets); the repository starts at v2 and
does not contain a v1 executable. The fixture represents the existing v1 migration
contract, not a claim of having run an unavailable historical executable.

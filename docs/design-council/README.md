# Design council

Every design was shown to a council of Claude models. All members look at the same pictures, say what is missing and give
marks from 1 to 10, then the next round follows. The aim is at least 9 from every member.

| Folder | Design | Since | Rounds | Last marks |
| --- | --- | --- | --- | --- |
| [web-interface](web-interface/README.md) | The page for phones, tablets and other PCs | v1.1 | 0 to 3 | 9, 9, 9 |
| [sci-fi](sci-fi/README.md) | Sci-Fi and its dashboard Fancy | v1.4 | 0 to 10 | Sci-Fi 9, 9, 9, 8<br>Fancy 9, 9, 9, 9 |
| [bridge](bridge/README.md) | Bridge and its dashboard Bridge Fancy | v1.8 | 1 to 7 | 9, 9, 9.4, 9 for both |
| [braid](braid/README.md) | Braid and its dashboard Braid Fancy | v1.10 | 1 to 3 and a last look | 9 from all five for both |

## What is in a folder

| Name | Content |
| --- | --- |
| `README.md` | The log: members, criticism, changes and marks of every round |
| `round-00`, `round-01`, ... | The pictures the members judged in this round |
| `final` | The finished design (Braid) |
| `capture.ps1` | Makes the pictures of a round without administrator rights (designs of the desktop app) |

## Sample data

The dashboards of the desktop app are drawn from the readings in [sample-data](sample-data), so the rounds can be compared.

| File | Content |
| --- | --- |
| `idle.json`, `load.json` | A PC at rest and under load, used for all desktop designs |
| `hot.json` | The same PC close to its heat limit: processor at 93 of 95 °C (Braid) |
| `laptop.json` | A laptop without graphics card and fan sensor (Braid) |
| `threads64.json` | A processor with 64 threads (Braid) |
| `real-limited.json` | A recording of a real PC without administrator rights, the base of the other files |

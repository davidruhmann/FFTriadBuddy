# FFTriadBuddy fork changelog

This log tracks changes on `開發玩家對戰` since [MgAl2O4/FFTriadBuddy at 425f72e](https://github.com/MgAl2O4/FFTriadBuddy/commit/425f72ecb3ba1580943e62b83097a0bf5a4e69e7), the shared base for game patch 7.25. Dates refer to commits, not releases.

Add new entries at the top with the date, commit, and impact on players or developers. To review the full fork history, run `git log --oneline 425f72e..HEAD` on this branch.

## 2026-12-28

- Migrated the desktop app to .NET 11 and disabled automatic updates. Extract all files in the release ZIP and install the .NET 11 Desktop Runtime. Updated the Python training dependencies. (`13ad441`)
- Added Immortal Remains, Kam'lanaut, Eald'narche, and Necron. Renumbered King Elmer III from 444 to 448 and added icons for IDs 445–448. (`adf6b05`)
- Added the Hume black mage in Lower Jeuno, with Kam'lanaut as a reward. The empty opponent record moved to ID 131. (`adf6b05`)
- Converted the WPF project to SDK-style format while keeping .NET Framework 4.8. MSBuild now packages assets before the build and creates a versioned ZIP after Release builds. (`a802b16`)

## 2025-12-10

- Fixed incorrect move suggestions in the overlay by updating how it tracks the board and remaining cards across scans. (`5af64d2`)

## 2025-12-09

- Updated PvP simulations for unknown decks. Added a Player entry to the opponent list and a red or blue side selector on the screenshot page. (`6a73a43`)

## 2025-12-06

- Added a workflow for exporting corrected card digits, retraining the recognition model, and applying the new weights. The scripts are in [ml/patternMatch](ml/patternMatch/). (`3959d5d`)

## 2025-12-05

- Added initial player-versus-player (PvP) support. The opponent deck starts empty and fills in as the opponent plays cards. (`8e7ca8e`)

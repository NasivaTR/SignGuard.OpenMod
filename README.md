# SignGuard.OpenMod

**Log every sign edit and block banned words, links and IP addresses, even when disguised.**

![OpenMod](https://img.shields.io/badge/OpenMod-3.8%2B-7c3aed?style=for-the-badge) [![NuGet](https://img.shields.io/nuget/v/SignGuard.OpenMod?style=for-the-badge&color=16a34a)](https://www.nuget.org/packages/SignGuard.OpenMod) [![License](https://img.shields.io/badge/License-MIT-64748b?style=for-the-badge)](https://github.com/NasivaTR/SignGuard.OpenMod/blob/main/LICENSE)

[**Download**](https://github.com/NasivaTR/SignGuard.OpenMod/releases/latest) · [RocketMod version](https://github.com/NasivaTR/SignGuard)

## Features

- Catches spaced letters, leetspeak, colour tags, zero-width and look-alike characters.
- `Censor`, `Block` or `Clear`, with whitelist and custom regex rules.
- JSON audit log, Discord webhook, `/signtp` and `/signedit` for staff.
- Optional punishment command after repeated violations.

## Setup

```text
openmod install SignGuard.OpenMod
openmod reload
```

Settings are created in `OpenMod/plugins/SignGuard.OpenMod/`. Manual install: put the DLL files from [Releases](https://github.com/NasivaTR/SignGuard.OpenMod/releases/latest) into `OpenMod/plugins/`.

## Commands

| Command | Permission | What it does |
| --- | --- | --- |
| `/signguard add <word> [word\|prefix\|contains]` | `SignGuard.OpenMod:commands.signguard` | Adds or updates a banned word. |
| `/signguard remove <word>` | `SignGuard.OpenMod:commands.signguard` | Removes a banned word. |
| `/signguard list` | `SignGuard.OpenMod:commands.signguard` | Lists the rules. |
| `/signguard test <text>` | `SignGuard.OpenMod:commands.signguard` | Shows which rule would match. |
| `/signedit [#id] <text>` | `SignGuard.OpenMod:commands.signedit` | Edits a sign. |
| `/signtp <id>` | `SignGuard.OpenMod:commands.signtp` | Teleports to a logged sign. |
| *(permission)* | `signguard.bypass` | Skips the filter. |
| *(permission)* | `signguard.ignorelog` | Edits are not logged. |

Permission example:

```yaml
# Staff only
- SignGuard.OpenMod:commands.signguard
- SignGuard.OpenMod:commands.signedit
- SignGuard.OpenMod:commands.signtp
```

## Configuration

`config.yaml`

```yaml
# Print startup and diagnostic logs
debugMode: false
# Send Discord embeds
enableWebhook: false
# Discord webhook URL
webhookUrl: ""
# Write signguard-logs.json
logToFile: true
# Turn the filter on
filterEnabled: true
# Censor, Block or Clear
action: Censor
# Block URLs and invites
blockLinks: true
# Block IPv4 addresses
blockIpAddresses: true
# Domains that stay allowed
allowedDomains: []
# Punish repeat offenders
enablePunishment: false
# Violations before punishment
punishmentThreshold: 3
# {player}, {steamid}, {count}. {player} becomes the Steam ID if the name could change the command; prefer {steamid}
punishmentCommand: ""
# Reset the counter afterwards
resetViolationsOnPunishment: true
# Chat icon
chatIconUrl: "https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/72x72/1f6e1.png"
# Mode: Word, Prefix or Contains
bannedWords:
  - word: badword
    mode: Word
  - word: prefixword
    mode: Prefix
# Never filtered
whitelist:
  - safeword
  - normal
# Extra regex rules
customRegex: []
# Character substitutions
leetMap:
  - from: "4"
    to: "a"
  - from: "@"
    to: "a"
  - from: "3"
    to: "e"
  - from: "1"
    to: "i"
  - from: "0"
    to: "o"
  - from: "5"
    to: "s"
  - from: "$"
    to: "s"
  - from: "7"
    to: "t"
  - from: "8"
    to: "b"
  - from: "9"
    to: "g"
# Sign IDs or GUIDs to skip
ignoredSigns: []
```

## Translations

`translations.yaml`

```yaml
signs:
  blocked: "<color=#ef4444><b>[SignGuard]</b></color> <color=#e2e8f0>Your sign edit was blocked. Blocked:</color> <color=#facc15><b>{Matched}</b></color>"
  censored: "<color=#f59e0b><b>[SignGuard]</b></color> <color=#e2e8f0>Prohibited text was censored:</color> <color=#facc15><b>{Matched}</b></color>"
  cleared: "<color=#ef4444><b>[SignGuard]</b></color> <color=#e2e8f0>Your sign text was cleared. Blocked:</color> <color=#facc15><b>{Matched}</b></color>"

commands:
  signguard:
    usage: "<color=#38bdf8><b>[SignGuard]</b></color> <color=#e2e8f0>Usage: /signguard &lt;add|remove|list|test&gt; ...</color>"
    add_usage: "<color=#38bdf8><b>[SignGuard]</b></color> <color=#e2e8f0>Usage: /signguard add &lt;word&gt; [word|prefix|contains]</color>"
    invalid_mode: "<color=#ef4444><b>[SignGuard]</b></color> <color=#e2e8f0>Invalid match mode</color> <color=#facc15><b>{Mode}</b></color><color=#e2e8f0>. Use word, prefix, or contains.</color>"
    add_success: "<color=#4ade80><b>[SignGuard]</b></color> <color=#e2e8f0>Added banned word</color> <color=#facc15><b>{Word}</b></color> <color=#94a3b8>({Mode})</color><color=#e2e8f0>.</color>"
    add_updated: "<color=#4ade80><b>[SignGuard]</b></color> <color=#e2e8f0>Updated banned word</color> <color=#facc15><b>{Word}</b></color> <color=#94a3b8>({Mode})</color><color=#e2e8f0>.</color>"
    remove_usage: "<color=#38bdf8><b>[SignGuard]</b></color> <color=#e2e8f0>Usage: /signguard remove &lt;word&gt;</color>"
    remove_success: "<color=#4ade80><b>[SignGuard]</b></color> <color=#e2e8f0>Removed banned word</color> <color=#facc15><b>{Word}</b></color><color=#e2e8f0>.</color>"
    remove_not_found: "<color=#f59e0b><b>[SignGuard]</b></color> <color=#e2e8f0>Banned word</color> <color=#facc15><b>{Word}</b></color> <color=#e2e8f0>was not found.</color>"
    list_empty: "<color=#94a3b8><b>[SignGuard]</b></color> <color=#e2e8f0>No banned words configured. Whitelist: {WhitelistCount}, CustomRegex: {RegexCount}.</color>"
    list_header: "<color=#38bdf8><b>[SignGuard]</b></color> <color=#e2e8f0>Banned words ({Count}) | Whitelist: {WhitelistCount} | CustomRegex: {RegexCount}:</color> <color=#facc15>{Words}</color>"
    test_usage: "<color=#38bdf8><b>[SignGuard]</b></color> <color=#e2e8f0>Usage: /signguard test &lt;text&gt;</color>"
    test_match: "<color=#ef4444><b>[SignGuard Test]</b></color> <color=#e2e8f0>MATCHED</color> <color=#facc15><b>{Rule}</b></color> <color=#94a3b8>[{RuleType}]</color> <color=#e2e8f0>| Normalized:</color> <color=#38bdf8>{Normalized}</color>"
    test_clean: "<color=#4ade80><b>[SignGuard Test]</b></color> <color=#e2e8f0>CLEAN | Normalized:</color> <color=#38bdf8>{Normalized}</color>"
  signtp:
    usage: "<color=#38bdf8><b>[SignGuard]</b></color> <color=#e2e8f0>Usage: /signtp &lt;id&gt;</color>"
    not_found: "<color=#ef4444><b>[SignGuard]</b></color> <color=#e2e8f0>No sign found for session ID</color> <color=#facc15><b>#{Id}</b></color><color=#e2e8f0>.</color>"
    success: "<color=#4ade80><b>[SignGuard]</b></color> <color=#e2e8f0>Teleported to sign</color> <color=#facc15><b>#{Id}</b></color> <color=#94a3b8>({X:F1}, {Y:F1}, {Z:F1})</color><color=#e2e8f0>.</color>"
  signedit:
    usage: "<color=#38bdf8><b>[SignGuard]</b></color> <color=#e2e8f0>Usage: /signedit [#id] &lt;text&gt; (use \"\" to clear, \\n for newline)</color>"
    no_target: "<color=#ef4444><b>[SignGuard]</b></color> <color=#e2e8f0>Look directly at a sign within 15m or specify a valid #id.</color>"
    invalid_text: "<color=#ef4444><b>[SignGuard]</b></color> <color=#e2e8f0>Unturned rejected that text (exceeds 230 UTF-8 bytes, 8 newlines, or invalid rich text).</color>"
    success: "<color=#4ade80><b>[SignGuard]</b></color> <color=#e2e8f0>Updated sign</color> <color=#facc15><b>#{Id}</b></color><color=#e2e8f0>.</color>"
```

## Good to Know

- The latest 50 signs are kept for `/signtp`, also across restarts.

## Support & Contact

Discord: `nasiva` · [Report an issue](https://github.com/NasivaTR/SignGuard.OpenMod/issues)

MIT licensed, provided "as is" without warranty. Default chat icons are [Twemoji](https://github.com/twitter/twemoji) graphics, CC-BY 4.0.

# What changed in Account Switcher

The original switcher, the PC transfer work and the session controls share the same dashboard. Transfer and session controls were developed independently after v0.1.0 and came together in the next merge.

| Feature | First shipped or added | What changed since |
| --- | --- | --- |
| One-click Switch and Open | v0.1.0 | The desktop gets a normal quit request. If it ignores the first request, the switcher can invoke the original window’s Quit menu even after focus changes. A failed quit leaves the login unchanged. |
| Account checks | v0.1.0 | v0.1.1 preferred a cached CLI. The fix restores the bundled CLI as the default and separates client errors from expired sign-ins. |
| Account list | v0.1.0 | Add account, active highlight, short or full email, custom names and order remain. A blank order now means automatic. |
| Dashboard and Quick view | v0.1.0 | The tray icon and configurable Ctrl + Alt + U shortcut still open Quick view. The dashboard makes room for progress messages. Both views support keyboard navigation. |
| Usage | v0.1.0 | Five-hour and weekly percentages, countdowns, optional local reset times, credits, reset counts and available usage details remain. Stale readings are marked. |
| Notifications | v0.1.0 | Low-allowance alerts were joined by optional five-hour reset alerts. Alerts use existing readings and send no prompts. |
| Move accounts to another PC | 00c9988 and b0d6b54 | Layout import expanded to selected profile lists, import preview and resumable sign-in. Credentials stay on the original PC. Existing profiles on the same PC do not need to be imported. |
| Start session and Start all sessions | [PR #1](https://github.com/itsbsiddharth/chatgpt-account-switcher/pull/1), v0.1.1 | The merge kept the manual controls and added duplicate filtering, explicit allowance checks and feedback from later meter readings. The bulk button now counts eligible accounts. |
| Windows integration | v0.1.0 | Installer, portable build, tray startup, single-instance activation and window placement remain. |

## Why every account could look offline

The original dashboard offered **Sign in again** on every saved account. Its presence alone never meant the session had expired. The session-controls change also changed which Codex executable the switcher preferred. On the affected installation the cached client omitted a required identity field. That stopped verification before the quit step. The dashboard continued showing earlier meter readings, and the session buttons required fresh ones.

The [integration merge](https://github.com/itsbsiddharth/chatgpt-account-switcher/commit/b0eb3ed) retained that client preference. The subsequent compatibility fix prefers the bundled client again without relaxing the identity requirement. See [verification](verification.md) for the reproduction and test results.

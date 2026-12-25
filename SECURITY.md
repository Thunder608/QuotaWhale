# Security / 安全说明

- QuotaWhale does not collect telemetry. Provider-specific balance/posted-usage queries are sent only to the chosen provider's documented service or its installed official CLI after the user enables that source. No model-inference request is needed for balance polling.
- Official DeepSeek mode stores only a user-entered key, protected on the current Windows user account with DPAPI. Do not paste API keys into chat, issue reports, command lines or repository files. DPAPI is protection at rest, not an isolation boundary from other programs running as the same user.
- Bailian balance may require the separately authenticated official CLI. Its own telemetry/credentials are governed by the CLI, not QuotaWhale. API inference keys do not imply account billing access.
- Local usage history is separate from official posted account consumption. Unavailable, unknown, unauthenticated, stale and zero must remain distinct. No fake history or cost from balance deltas; no automatic top-up or recharge.
- Runtime configuration, account snapshots, API credentials, real logs and project names never belong in git. Downloads are local only; the plugin does not read browser sessions, inject code or modify Codex binaries or auth configuration.
- The installer uses a current-user, limited-permission scheduled task; it checks its own payload and only changes its own managed files. Uninstall retains personal data and rollback copies by default.
- For vulnerability reports, avoid public messages containing secrets, real accounts, transcripts or full logs. Use the repository owner's private reporting channel if available; redact all identifying values.

This is a release candidate. Fresh-machine, live provider account and Windows logon/hot-plug checks must be stated separately from synthetic tests. No code signing is claimed.
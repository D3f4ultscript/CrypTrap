# Security Policy

## Reporting a vulnerability

Please do not open a public issue for security problems (for example token leaks or unsafe file handling).

Use GitHub's private reporting instead: open the **Security** tab of this repo and click **Report a vulnerability**. You will get an answer as soon as possible.

## Good to know

- Account tokens are encrypted with Windows DPAPI (current Windows user) and stored in `%LocalAppData%\CrypTrap`.
- CrypTrap only talks to Roblox, Discord (local Rich Presence) and ipinfo.io (server city lookup).
- Never share your `.ROBLOSECURITY` token with anyone, including in bug reports.

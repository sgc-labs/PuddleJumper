# Contributing

Puddle Jumper is free software under the GNU General Public License, version 3 or later.

- **Licence:** by sending a change you agree it comes in under GPL-3.0-or-later, as the rest of the code does. There is no agreement to sign. Every code file (`.cs`, `.ps1`) starts with the SPDX line and the copyright line the other files use.
- **Start with an issue.** Say what is wrong or missing in plain words. Then we can agree on it before you spend time on code.
- **Who the app is for:** people who are not technical. A button for every fix, plain words, no jargon. Every window usable with a keyboard, a screen reader, high contrast and a larger Text size. `docs/review-checklist.md` lists what a change is checked against.
- **Shared code** is in the submodule `lib/sgc-shared`. It is changed in its own repository, not here.
- **Tests:** a change comes with a test that fails without it. `tests\check.ps1` runs the checks (with the .NET SDK installed for your account only, in `%LOCALAPPDATA%\Microsoft\dotnet`). The build treats warnings as errors.
- **Privacy:** never put a real name, address, IP address, key or path of yours in code, tests or issues. `tests\check.ps1` and the build on GitHub fail a change that holds an e-mail address, a `C:\Users\<you>` path or a public IP address (`tools\Test-PersonalData.ps1`). The rest is up to you.
- **Security problems** go through the private route in `SECURITY.md`, not a public issue.

## Commit messages

- Start with a prefix: `fix:`, `feat:`, `docs:`, `test:`, `refactor:`, `chore:`, `ci:` or `build:`.
- Keep the subject to 72 characters, in the imperative ("add", not "added").
- Leave issue numbers out of the subject.
- Add a body only to say why the change was needed.

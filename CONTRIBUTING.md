# Contributing

Thank you for wanting to help. Puddle Jumper is free software under the GNU General Public License, version 3 or later, and always will be.

- **Licence:** by sending a change you agree it comes in under GPL-3.0-or-later, as the rest of the code does. There is no agreement to sign. Every code file (`.cs`, `.ps1`) starts with the SPDX line and the copyright line the other files use.
- **Start with an issue.** Say what is wrong or missing in plain words, so we can agree on it before you spend time on code.
- **Who the app is for:** people who are not technical. A button for every fix, plain words, no jargon, and every window usable with a keyboard, a screen reader, high contrast and a larger Text size. `docs/review-checklist.md` lists what a change is checked against.
- **Shared code** is in the submodule `lib/sgc-shared` and is changed in its own repository, not here.
- **Tests:** a change comes with a test that fails without it. `tests\check.ps1` runs the checks (with the .NET SDK installed for your account only, in `%LOCALAPPDATA%\Microsoft\dotnet`); the build treats warnings as errors.
- **Commit messages** start with `fix:`, `feat:`, `docs:`, `test:`, `refactor:`, `chore:`, `ci:` or `build:`, and say why, not only what.
- **Privacy:** never put a real name, address, IP address, key or path of yours in code, tests or issues. `tests\check.ps1` and the build on GitHub fail a change that holds an e-mail address, a `C:\Users\<you>` path or a public IP address (`tools\Test-PersonalData.ps1`); the rest is up to you.
- **Security problems** go through the private route in `SECURITY.md`, not a public issue.

Be kind. People here are volunteers, and many users are in places where the internet is not free.

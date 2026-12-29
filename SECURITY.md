# Security

**Please do not report a security problem in a public issue.** Open the **Security** tab of this repository and choose **Report a vulnerability**. Only the maintainers can read it.

Say which version you have, what you did and what happened. You do not need to write an exploit. Leave out anything personal.

- We aim to answer within a week, and say so if it will take longer.
- We tell you when the fix is out, and credit you if you want that.
- Please keep the details private until then.

**Updates:** the app installs a new version only if its size and SHA-256 are the ones GitHub gives and the release's `SHA256SUMS.txt` lists the same hash. That proves the file is the one we published on GitHub. It does not protect against someone who has taken over our GitHub account.

**Supported:** only the newest release, until version 1.0.

**In scope:** everything in this repository: the app, its elevated helper, the installer, the sharing program and the scripts. Problems in Tor, Windows or the Snowflake library belong with those projects. Tell us too if the way we use them makes one worse. [The page for reviewers](docs/security-reviewers.md) says where to start.

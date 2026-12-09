# Decisions

Puddle Jumper's own design and architecture decisions, newest first. The family's are in `lib/sgc-shared/docs/decisions.md`. Each says what was decided, by whom, and why. A decision here is changed only by a newer one above it.

## 9 Dec 2026

**The WiX installer gets an upgrade code of its own, not the 0.8.0 beta's** (Product Owner, for #109). The beta's MSI was made by Velopack, with the upgrade code `{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}`. Keeping that code would let 0.9.0 replace the beta in place. A new code means Windows sees two different programs, so anyone with the beta removes it first and then installs 0.9.0. The beta was a public pre-release, but by GitHub's counts on 9 Dec 2026 its MSI had been downloaded 5 times and its release page seen by 2 people, the Product Owner's and the project's own tests among them, so at most one or two others can have it. A clean start is worth more than an upgrade path for so few, and it spares the new installer every trace of Velopack's.

What follows from it:
- The 0.9.0 release notes tell a beta user to remove the beta first (Settings > Apps, or **Remove Puddle Jumper** in its own Settings, which removes sharing with it), then install 0.9.0 and set it up again.
- The beta's own release page and its installer say "To update, install the next version over this one." Installed over, 0.9.0 would sit beside the beta as a second copy. The published page is the Product Owner's to change.
- `docs/for-it-departments.md` names the new code when the WiX build exists.

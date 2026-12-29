# Puddle Jumper design language

How Puddle Jumper applies the family's [design system](https://github.com/sgc-labs/sgc-shared/blob/main/DESIGN_SYSTEM.md), window by window: the rules and reasons that the code cannot show. The words and numbers are in the code, and tests hold them:

| What | Where |
|---|---|
| Colours, sizes, spacing, type | sgc-shared's `src/Sgc.Shell/Design` |
| The main window's words | `SnowflakeSummary.cs`, `SnowflakeServiceControl.cs` |
| The answers in About, the questions | `Wording.cs`, `ConfirmWords.cs` |
| The setup window's words | `SetupWording.cs` |
| How many words each window shows | `WordBudgetTests.cs`, `PjSetupWordingTests.cs`, `RealAboutProgressTests.cs` |

## 1. The two ideas

- **Brand.** Each window has one large statement, and everything else is quiet.
- **Words.** A window shows few words. Anything that explains is behind a closed "Learn more" or an info glyph. What a person agrees to is never hidden: before the first Start sharing, the main window says who will connect and what they can see.

## 2. Character

Calm, capable and kind: a well made piece of infrastructure, not a toy and not a security product.

| Is | Is not |
|---|---|
| Quiet, with one clear thing to look at | Busy, with every state shouting |
| Plain words a beginner knows | Jargon, "the proxy", "the service", "the host" |
| Honest: what is shared is one click away | Consent hidden behind friendliness |
| Still, but for the mark in About | Spinners, pulsing, neon, glass |

The banner in About is the one place for decoration: the title bar's colour carried on down behind the large mark, with a few faint stars. The ring is one colour, because a ring split in blue and orange reads as another well-known pair of rings.

## 3. Colour

Every colour is a token. `BrandTheme.Follow` swaps the set at the top level of the application's resources; a swap inside `Brand.xaml` does not reach windows that are already open.

- `AccentText` and `DangerText` differ from the fills `Accent` and `Problem`: text needs 4.5 to 1, a fill 3 to 1.
- `Good`, `Paused`, `Warning` and `Problem` are never the only signal. Each has its own shape (circle, ring, triangle, diamond) and a word.
- **High contrast** uses only Windows' system colours, and a test fails if one of ours gets in. A change from one contrast theme to another is followed while the app is open. `BrandTheme.Follow` looks again a second after Windows' last report, because the first can come before WPF has the new colours.

## 4. Contrast

Every pairing the design uses is in sgc-shared's `BrandContrast.Pairings`. Its `ContrastTableTests` works out each ratio in light, dark and Windows' four contrast themes, fails below 4.5 to 1 for text and 3 to 1 for shapes (WCAG 2.2), and prints the whole table. Lines that need no 3 to 1 are in `BrandContrast.UncheckedLines`, each with the reason.

## 5. Type

Segoe UI Variable where Windows has it, Segoe UI otherwise. Every style follows Windows' Text size, and the layout grows with it. Neighbours differ by one size step at most. No all capitals, no italics. A window has at most one `Hero` and four sizes, besides the figure and the words in a tile.

## 6. Spacing

A 4 point grid. Windows have a 28 px side gutter, card rows 20 px. The smallest control is 36 px high.

## 7. Motion

The family's rules are in DESIGN_SYSTEM section 9. One thing repeats, the mark in About (9.4), and 9.5 says when it stands still. A screen reader is told when the state changes, not when only a number in it does.

## 8. Icons

The library's own, drawn as vectors, so they never depend on a font. No icon stands alone: its control has a name.

## 9. Components

All are in sgc-shared's `src/Sgc.Shell/Design`. What a style does not say for itself:

- **Stat tile.** A figure too wide for its tile is drawn smaller, down to half its size, then cut on one line. While it is cut, the tile takes the keyboard and shows the whole figure in a tooltip.
- **Quiet danger button.** Danger text and an edge, so it is told apart by a shape too.
- **Info glyph.** It expands and collapses; it is not an on and off switch. Open is shown by a solid "i", not by colour alone.
- **Shield.** A button whose press always ends in Windows' permission question wears the Windows shield. The shield is drawn and not spoken, so the button's hint says "Windows asks for your permission."

## 10. Word budget

`WordBudgetTests` counts the words on show in each real window, in each state, and the words behind Learn more. The recorded number is the true one, so a sentence added or cut fails the test. A number goes up only on purpose.

1. One statement in a window, then at most one short line. A line says what to do or what happens next, never why, and aims for eight words.
2. What a person must know before agreeing is never shortened away and never behind Learn more: who is moved, what is deleted, what else is saved, a warning about Tor.
3. No sentence under a control. Its label is its meaning. If a person might wonder, the answer is behind its info glyph. The exception is a fact a person needs to use the control well: it is on show in a short line while it applies, and in the control's hint.
4. A hint for a screen reader is there only for what the label leaves out.
5. What a press comes to takes the place of the state's line for ten seconds, in eight words or fewer.
6. While nobody has shared yet (Ready to start), the main window says who will connect and that they can see this PC's internet address. Every other fact a person might refuse over is behind Learn more: who else sees the address, that what people send is encrypted, that they cannot reach the person's files, that sharing carries on after a restart, that there is no data limit unless one is set, and that Puddle Jumper opens at sign-in unless that is off in Settings. Until the account has started sharing, Start sharing is only in the window and not in the tray menu, as it may ask about Tor first (`StartsInWindow`).

## 11. The windows

Puddle Jumper is the thing that shares. Nothing says "the proxy" to a person.

### 11.1 Main window

420 by 376, and it cannot be resized: it grows with Windows' text size and on nothing else. From the top, which is also the order of the keyboard and a screen reader: the title bar; a strip while there is a notice; the picture; the statement, a headline of at most five words on one line and then a short line with **Learn more** after it; the button; and the bar, with today's figure, **Settings** and **About**.

- **The picture** says what the statement says, in shapes, so a screen reader does not meet it. The ring is lit while sharing works, and the craft comes through it while people are being helped. In every other state the ring is dark. The first people after sharing was off are the app's one signature moment.
- **Nothing moves.** A notice, and the text Learn more opens, take their room from the picture. The button and the bar stay where they are in every state, and with no button its room is kept (`MainWindowDesignedSizeTests`). At large text the picture gives way before a word does, and the statement scrolls last (`MainWindowTextSizeTests`).

The words of each state are in `SnowflakeSummary`. This is when each is said, where that is not plain:

| State | Said when | Button |
|---|---|---|
| Ready to start | this account has never started or stopped sharing | Start sharing |
| Not sharing yet | the same, on a standard account where something must be put in place first | none |
| Switched on, or Stopped, on another account | sharing's folder is closed to this account, so only what Windows says of the service and the numbers written once an hour are known. Sharing may have paused itself, so it is drawn as paused, never green, and the line says "It may be paused." With the numbers Learn more says "Numbers up to 14:00."; the line says "The server was not answering at 14:00." when that was so. There are none before the first are written, or when they are over two hours old | by what Windows says. Settings is there, with the shield, only for an administrator while no account sees the numbers |
| Checking… | nothing has answered, in the first three minutes after Puddle Jumper started | none |
| Sharing is not ready yet | an open window has had no answer for 15 seconds. The tray stays at Checking | Start sharing |
| Starting up | from the press, for 30 seconds, and up to three minutes while Windows says it is starting | none, then Stop sharing once sharing itself says it is starting |
| Starting soon | the service is stopped, starts a while after Windows does, and Windows started less than five minutes ago | Start sharing |
| Not running | Windows says the service is there and stopped. In the first three minutes Learn more says sharing may start by itself | Start sharing |
| Did not stay on | a start was accepted, and then Windows says it stopped, or nothing answers for three minutes | Start sharing |
| Cannot check sharing | Windows says the service runs, and its status page does not answer | Stop sharing |
| Sharing did not start | a start was refused and nothing says why. It gives way to the next state that is known | Start sharing |
| Stopped, with its day or no line | it cannot be told whether the stop lasts through a restart | Start sharing |
| Stopped until this PC restarts | the sharing program in use is from 0.9.1 or before, or one the app does not know: those may forget a stop | Start sharing |
| Settings were reset | the settings were damaged, so the data limit could not be read back. A limit may be gone, so sharing starts only once the settings are saved. Every account is told, and any administrator may save them. The tray offers no Start sharing | Open Settings |
| The data count was lost | a data limit was set, and the file with the totals was damaged or a newer version wrote it. Learn more says that this month can go over the limit. The tray opens the window and offers no Start sharing | Start sharing |
| Data count not saved | a data limit is set, and the totals could not be saved for five minutes. Sharing goes on by itself once they can be | Stop sharing |
| Switched off | the service is disabled in Windows, or sharing's settings say it is off | Start sharing |
| Snowflake is missing | the program is not at its name. Start sharing puts it back from Puddle Jumper's copy | Start sharing, or Open the download page when there is no copy |
| Blocked by your antivirus | Windows answered a start with "virus infected". A missing program comes first | Check again and Open Windows Security. Once that was opened the line says where to look in any antivirus, and Check again is the main one |
| Connections are failing | the last 6 people in a row could not connect, the Tor Project's servers answer, and nobody is connected | Stop sharing |
| This PC is offline | sharing is on, a Tor Project server does not answer, nobody is connected, no working adapter has a way out over IPv4 or IPv6, and Windows says there is no connection, or, where it does not look for a proxy, a local one only. A web filter alone never makes it say so, and it is never said where a proxy is set, or before Windows 10 version 2004. It comes before a rule | Stop sharing, and Open network settings |
| Blocked by Windows Firewall | nobody is connected, and a rule made on this PC stops the kind of traffic that is failing, for the sharing program or every program, on every network this PC is on. Learn more names the rule | Stop sharing, and Open firewall settings. An account that cannot change it gets no link, and Learn more says who can |
| No new connections | people are connected, and a Tor Project server did not answer or its name is blocked. The line says how many are being helped | Stop sharing |
| Data limit reached | the month's limit or the day's share of it is used. The line says when sharing goes on, and Learn more which of the two it was. In a month still to come (the PC's date was or is wrong) it says to raise the limit | Stop sharing |
| Something went wrong | a run could not start. Nobody is connected in it | Stop sharing |
| Cannot check sharing, with a newer version to get | this version does not know the state it was told, so it may still be on | Open the download page |

- **Connections are failing.** With outbound UDP blocked, every match failed (4 of 4 in a test machine) while the window said that sharing was ready. A stricter home router alone sees some fail (2 of 6 one evening). Six in a row is about 9 minutes on a blocked network, and rare on one that works. The app cannot tell what blocks the connections, so it names what may, and not how to unblock it.
- **Something went wrong has no "Try now".** The sharing program waits five minutes after such a run, and only a new process clears the wait. The people signed in may not stop the service, so a button would need Windows' permission.
- **A stricter router is a note, not a warning.** The ring stays lit, since nothing needs changing.
- **While sharing works,** Learn more says `Stop sharing while a VPN is connected. Press Start sharing afterwards.` The app does not look for a VPN, so it says this to everyone. Then: "Your firewall may show addresses you do not know. Many are people you are helping." "Many", not "all": the servers sharing uses are among them.
- **"Windows Firewall is off."** is a notice beside the state: sharing is as well as it was, but the rule that keeps people off the home network does nothing. It is said while sharing is on and the firewall is off for every network this PC is on. An administrator gets Open firewall settings; another account is told who can turn it on. Where another maker's firewall is on, or Windows does not say, nobody is asked for anything.
- **The figures.** A figure says what it counts and for how long. It counts connections, not people: one person can make several. Those open now are counted too, so it never shows fewer than "Helping 3 people now"; when one ends, it can be one lower for up to 10 seconds. Pressing today's figure opens Connections. "This month" starts on the day the data limit does. A PC that began later says "since 5 Dec".
- **A standard account** is offered nothing that Windows would only refuse: the line says who can do it. The installer gives everyone signed in the right to start and stop sharing. Windows is asked whether this account has it (`MayControl`), and if it cannot answer the button stays.
- **After a press.** When a run of the helper did not finish, its whole reason is behind Learn more for a minute after the progress window closes. The line says "Nothing was changed." only when that is certain, and "It may be only part done." otherwise.
- **One notice at a time,** the first that is true (`NoticeRules.Pick`): an update the person started; Windows Firewall off, with a button to turn it on; a newer version; an earlier sharing program; what an update brought; Windows Firewall off with nothing to press. All but the first wait while the state is not known yet or something is wrong with sharing. Learn more says then that a newer version is out.
- **A newer version** is one line with links, there only when the check found one: **Update**, then **Install** if the window was not in front when the download ended, or **Try again**; **Later** beside it, and **Cancel** while it downloads. A copy that cannot update itself gets **Download page**, which is fixed and never read from the feed. The check runs 5 minutes to 6 hours after each start, then every 20 to 28 hours, at random. It reads GitHub's releases feed and a newer release's details, with nothing that identifies the PC. A check that fails shows nothing. Why the feed: `docs/decisions.md`, 15 Dec 2026.
- **"Sharing is not up to date."** is said to an administrator while sharing runs with an earlier version's program, which an update could not replace. **Update sharing** does what Start sharing does then: Windows asks, and the program is replaced. The line is away while that goes, and back if it fails.
- **After an update** the strip says "Updated to 0.9.2.", with **What's new** when the version added something, and **Hide**. Both put the note away for good. Where a link or a button is gone after its press, the keyboard goes to the main button, or to the statement. A key held down presses one button, once. What tells an update from a new install: `docs/decisions.md`, 22 Dec 2026.

### 11.2 Settings

Cards of switches and number boxes, then Window, Privacy and Remove. One size, 512 by 662, less on a small screen. **Close settings** and **Save** are in a footer that is always in view. In a row the words and their "i" are on the left, the number box, its unit and the switch on the right. `TextScaleLayoutTests` measures the columns at 100% to 225%.

- **Names.** A box is named by its visible label first, so a voice command says what is on screen. A name never ends in a full stop or an ellipsis (`AccessibleNamesTests`).
- **What went wrong** can be selected and copied but reports itself as text (`StatusText`). The cost: a screen reader cannot go through it by character. **Not tried:** whether copying can be done by ear, with Narrator or NVDA. If not, it can be made a field again.
- **A wrong number** is said under its own row as it is typed. It says what to type, and does not blame. Save is off until all are mended.
- **It says Close settings and not Cancel:** a person who opened Settings to look has nothing to cancel. With changes that Save would write, it asks first.
- **The theme** is shown at once in every open window (`ThemeTrial`). Save keeps it; closing without Save puts the saved one back.
- **Delete logs** works once Keep logs is off. It saves the window's other changes too, and says so.
- **Pause on battery** is shown when Windows reports a battery or gives no answer. Hiding it never changes what is saved.
- **A limited-data connection** is Windows' "metered". Windows often does not mark a phone's hotspot, so the switch's note says to set that, and nothing promises a pause there. When Windows cannot tell, a line says so.
- **The person's own choices** (the theme, Keep on top of other windows, Open Puddle Jumper when I sign in to Windows, Check for new versions) need no permission. One that Windows refuses is named, and the ones saved before it are put back. A standard account can change these and only see the rest.
- **After a settings reset** the notice says to check the data limit and press Save. The keyboard starts at that limit. Save is on though nothing was changed, sends every setting, and is what ends the wait.
- **The speed limit** can take a moment to read. The window opens without it, with its row greyed, and fills it in.
- **Updated while it was open.** A notice at the top, with one button. "Not sure" is never "replaced". Start sharing and Stop sharing are not held back: stopping is a safety action, and neither uses this copy's helper.
- **A permission that was not given** is said in the strip above the footer. It goes at the next edit, but never sooner than three seconds, so a screen reader can fetch it.

Installing a newer Puddle Jumper replaces the sharing program. A person being helped then waits 9 to 13 seconds, with nothing lost, measured with the real client (`tests/snowflake-handover`).

### 11.3 Connections

The numbers besides today's. 420 wide, as tall as what it holds up to 662, then the page scrolls. From the top: the tiles for today and the month, and that one person can connect more than once; the countries while they are counted; the last 30 days as bars; and **Past months** with **Copy past months**.

- **The days** are the library's `DayChart`: connections and data in two rows, never two scales on one. Today is an outline, as it is still counting. A connection counts on the day it ends. A day with no entry says "nothing counted", never why.
- **Countries** are counted for as long as the sharing program runs, which a stop does not end, so the sentence says "Recent connections" and no more of when.
- **Another account** sees the two tiles, and the footer says they are updated every hour. It gets no days, no past months and no word about them. With sharing on and no numbers written down the window says "Numbers are not shown on this Windows account."
- When sharing stops answering it says "No numbers to show just now." and keeps nothing old on show. Its footer says when the numbers were looked at.

### 11.4 Progress

Working: the step in one sentence and a bar, with no buttons. Done or failed: a statement that names the job ("Settings are saved", "Settings were not saved"), the reason, and Close.

A reason of 13 words or fewer is shown whole, such as "The changes were undone. Press the same button to try again." A longer one is a short line that says whether anything was changed and what to do next, with the whole reason behind Learn more. When the helper offers a fix, its button is the main one. When another program answered Windows' permission step, the line keeps that cause on show, so a security event never looks like an ordinary refusal.

There is no Details button. The log file (About, Save a log file) says what the helper did in words from a closed list, so it can never hold a folder, an account or a computer's name.

### 11.5 About

The banner, one sentence, then what opens and closes, one at a time: **Is it safe for me?** and **What's new**. Under them are the links **Licence**, **Source code** and **Other software**, then getting help, with one line under it that says that nothing is sent by itself and that reports are public. What a press came to stands in that line's place and is scrolled into view. The buttons are **Check for a newer version**, **Save a log file**, **Report a problem** and **Close**. Closed, all of it fits a 1366x768 screen with no scroll bar (`AboutDesignedSizeTests`). With something open there is one, and the banner's colour goes on behind it.

- **Is it safe for me?** has the seven questions a beginner asks before sharing. The README has the same answers, word for word. It is in About because that is the one window a person can open both before the first start and after.
- **No legal advice.** The answer about the law points to the Tor Project's copy of the EFF's FAQ and says what it covers.
- **What's new** has the first four lines the changelog lists as added in the running version, and **All changes**. It is not there when nothing was added.
- **The legal lines** stand open at the foot, so nothing looks hidden: the copyright and no-warranty line, that Puddle Jumper uses Snowflake and is not made or endorsed by the Tor Project, and the trademark line. Here, and where its program is missing or blocked, are the only places the app names Snowflake, apart from the changelog's own lines (`PjVocabularyTests`).
- **Check for a newer version** asks even when the timed check is off, since the person asked. When it finds one, **Update to** and the version takes its place as the window's one blue button. Enter closes unless the keyboard is on another button. A press starts the update, and About says each step under the button, with **Cancel** while it downloads. An update that turns out to be no longer needed ends in the check's own answer. A copy that cannot update itself has **Get newer version**, which opens the download page. When it could not check it says so and offers that page. When the app was updated while it was open, it says so with **Open the new version**, then the blue one. A page that does not open is answered with its address.

### 11.6 Questions

A question, one line saying what happens, Learn more where there is more, and two buttons that say what they do, never Yes and No. Where something is lost, the safe one is the main button. Escape always presses the one that keeps things as they are.

- A question is heard once as it opens, with its line. The keyboard starts on a button, and the buttons do not repeat the question.
- What is deleted and who is moved is on the line, true of the moment: Remove Puddle Jumper says that people move only while it is helping.
- Asked from Save with logs turned off, both answers save the rest, and the line and the keep button's hint say so.
- Only a lower number of people at once is asked about. A higher one disconnects nobody.
- The warnings about Tor are shown whole.
- While a question is up, the window under it is switched off for a screen reader and voice control too (`ModalOwner`): Windows does that only for the mouse and keyboard.

### 11.7 Tray menu, tooltip and notifications

The menu begins with the state, as text. Then come **Open Puddle Jumper**, the one action the status offers, **Connections** once there is something to count, **Settings**, **About Puddle Jumper** and **Close Puddle Jumper**. While sharing is on, the close says that sharing stays on.

- The icon's words are "Puddle Jumper - " and the headline, and no more. While nothing is known they say "Checking", and the icon has no badge, since a ring would say paused.
- While the pointer rests on the icon a card shows the state and today's connections and data, with the hour they go up to on another account. It takes no keyboard and holds nothing to press. The window says the same, so the keyboard does not open it.
- **Start sharing** wears Windows' shield where Windows asks for permission. A start that has something to put right shows the window first: Windows' question belongs over it.
- Enter and Space on the icon open the window, on Windows 10 too.
- While nothing answers, the tray asks Windows about the service every 30 seconds at most. Once Windows says it is stopped it asks no more, except where this account may not see the numbers.
- An open menu is never swapped for a new one. It is restyled where it stands when Windows' look changes.
- The icon is added with no tooltip and given its words straight after. Windows builds the name a screen reader says from both, so one added with words was heard with the old words and the new.
- **Stop sharing** is followed by one notification, "Stopped until this PC restarts.", only while a sharing program that may forget a stop is in use. It has no title: Windows already shows the app's name.

### 11.8 Windows on the screen

One rule, in `ScreenFollower`, for the usable area of the screen the window is on: its size comes from the size it was designed at and the text size, held to 92% of the area and never below the window's own smallest; then it is moved just far enough that all of it is in view. Nothing is resized or moved while the person drags the window or while it is minimised. A size the person chose is kept.

Only the main window opens where it was left. About, Settings and Connections open in the middle of the window that asked, and lock it until they close (`SecondWindow`). Asked for one while another is open, the open one comes forward.

A scroll area is a keyboard stop only when there is something to scroll to. A Learn more that opens near the foot is scrolled into view once, and its header stays in sight while it has the keyboard.

### 11.9 Setup window

The family's setup window, sgc-shared's `Sgc.Setup`, with Puddle Jumper's name, mark, craft and words. `PjSetupWordingTests` counts every page.

- **Install** shows what a person needs before installing: what it is for, that the people who connect see this PC's address and cannot reach its files, and that nothing is shared until Start sharing is pressed.
- **Nothing is there to accept.** The GPL need not be accepted to use the app (its section 9). Links open the licence and the privacy policy.
- **What is said of sharing** is looked at again as a page opens: people can start and stop it while setup is open. The last page says when sharing is not ready or did not start, and what to press. After a removal it names any sharing files still on the PC, and the window stays open to be read, also when the app started the removal. Setup looks for them itself, since Windows Installer does not pass on what the app's helper says. It can see that a name is there and not whose it is, so it says an administrator can delete them only where the sharing was Puddle Jumper's as setup started.
- **A page says that nothing was changed** only when no job began. Any other says what is still on the PC, or what may be gone.
- **Options** is a small closed link on a first install: Let Puddle Jumper check for new versions and Open Puddle Jumper when I sign in to Windows, both ticked, and Add a desktop shortcut, not ticked. An update or a repair keeps every choice. A choice is saved only after the install worked, and only for the person signed in. Where setup cannot tell who that is, Options is not shown. A silent install reads and saves nothing.

## 12. The pictures and the tests

`DesignGalleryTests` and `RealAboutProgressTests` draw the real windows in light, dark and high contrast, with made-up data. Set `PJ_DESIGN_OUT` to a folder to write the pictures, at 100% and 150%. Without it the tests only check that everything draws. No picture is kept here, since an old one shows a window that is gone. The drawn stand-ins beside the tests are never shipped or published.

## 13. Decisions

- Windows' Fluent theme is the base. Every control that matters is restyled. No package, download or font is added.
- Light and dark both follow Windows, the band too.
- The sharing program's version is not in the main window: it meant nothing to a person. About shows the app's own.
- Not proposed: QR codes, a speed test.

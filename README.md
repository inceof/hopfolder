<h1 align="center">
  <img src="docs/images/icon.png" alt="" width="72"><br>
  HopFolder
</h1>

<p align="center"><strong>Your folder is already open. Jump to it from the Save As window.</strong></p>

<p align="center">
HopFolder is a small, free app for Windows. When an Open or Save window starts in the wrong place,<br>
press <kbd>Ctrl</kbd>+<kbd>G</kbd> and it goes to the folder you have open in File Explorer.
</p>

<p align="center">
  <a href="https://github.com/inceof/hopfolder/releases/download/v0.8.0/HopFolder_Setup_0.8.0_x64.exe"><img src="https://img.shields.io/badge/Download_for_Windows-v0.8.0_preview-008c76?style=for-the-badge" alt="Download HopFolder v0.8.0 preview for Windows"></a>
</p>

<p align="center">Free at home and at work · Open source · No administrator rights · <a href="README.tr.md">Türkçe</a></p>

<p align="center">
  <img src="docs/images/demo-en.webp" alt="Screen recording: a folder is open in File Explorer, a Save As window opens in another folder, Ctrl+G takes it to the open folder and the file name stays" width="100%">
</p>

<p align="center"><sub>A real recording with sample folders; the captions were added later.</sub></p>

## What it does

You are working in a project folder. You save something from another app, and the Save As window opens in Documents. So you click through the same folders again, several times a day.

HopFolder adds a small bar to that window. One click, or <kbd>Ctrl</kbd>+<kbd>G</kbd>, and you are in the right folder. The file name you typed stays.

<p align="center">
  <img src="docs/images/bar-en.png" alt="A Save As window with the HopFolder bar under it: three folders and the open menu" width="700">
</p>

- **Three folders, one click away.** The folder you last looked at in File Explorer, another open folder or tab, and your first favorite.
- **The rest in one menu.** All other open folders and tabs, your favorites and, if you turn them on, recent folders.
- **Go back.** After a jump, one button returns the window to the folder it was in.
- **Works when File Explorer is closed.** Add favorites in Settings, and the bar shows them for you to click.
- **Automatic, if you like.** Look at a folder in File Explorer, come straight back within 30 seconds, and the window is already there. Off until you turn it on.
- **Fits in.** Light and dark mode, your own shortcut, and six languages: English, Türkçe, 中文（简体）, हिन्दी, Español, العربية.

## Download

| | |
| --- | --- |
| **Installer** (recommended) | [HopFolder_Setup_0.8.0_x64.exe](https://github.com/inceof/hopfolder/releases/download/v0.8.0/HopFolder_Setup_0.8.0_x64.exe) |
| **Portable**: extract all files, then run `HopFolder.exe` | [HopFolder-0.8.0-win-x64-portable.zip](https://github.com/inceof/hopfolder/releases/download/v0.8.0/HopFolder-0.8.0-win-x64-portable.zip) |

For 64-bit Windows 10 and 11; so far tested on Windows 11. Nothing else to install.

**Windows may show a blue “Windows protected your PC” warning.** HopFolder is not code-signed yet, so Windows does not know the publisher. If you downloaded it from this page, choose **More info**, then **Run anyway**. You can compare the file with the published [checksums](https://github.com/inceof/hopfolder/releases/download/v0.8.0/SHA256SUMS.txt) first, or [build it yourself](docs/TECHNICAL.md).

## First steps

1. Start HopFolder. Its icon sits next to the clock, sometimes behind the **^** arrow.
2. Open a folder in File Explorer.
3. In any app, choose **Save As** or **Open**.
4. Press <kbd>Ctrl</kbd>+<kbd>G</kbd>, or click a folder in the bar.

Right-click the icon and choose **Settings** to add favorites or to change the shortcut and the language.

## HopFolder, QuickSwitch or Listary?

Other tools solve the same problem, and one of them may suit you better.

| | HopFolder | [QuickSwitch](https://github.com/JoyHak/QuickSwitch) | [Listary](https://www.listary.com/) |
| --- | --- | --- | --- |
| How you choose | A bar on the window, or <kbd>Ctrl</kbd>+<kbd>G</kbd> | A menu, <kbd>Ctrl</kbd>+<kbd>Q</kbd> | A search box with suggestions, <kbd>Ctrl</kbd>+<kbd>G</kbd> |
| Reads folders from | File Explorer | File Explorer, Directory Opus, Total Commander, XYplorer | File Explorer, Directory Opus, Total Commander, XYplorer and others |
| Also does | A button to go back | Pinned and clipboard folders, many options | File search and app launcher |
| License | Free, MIT | Free, GPL-3.0 | Free for personal use, paid for work |

All three have favorites and can switch automatically. Choose **QuickSwitch** or **Listary** if you use another file manager. Choose **Listary** if you also want to search all your files. Choose **HopFolder** if you use File Explorer and want your folders in sight, without a menu or a search.

<sub>Taken from the projects' own pages in December 2026. <a href="https://github.com/inceof/hopfolder/issues">Tell us</a> if something has changed.</sub>

## Good to know

- **It is a preview.** It works in the standard Open, Save and Select Folder windows of Windows. Some apps draw their own file window, and HopFolder does not appear there.
- **Apps running as administrator** need HopFolder to run as administrator too. You can restart it that way in Settings.
- **Not tested enough yet:** Windows in a language other than Turkish, apps running as administrator, network folders and several monitors with different scaling.
- **Your data stays on your PC.** HopFolder goes online for one thing only: once a day it asks GitHub whether there is a new version. It sends nothing about you or your folders, and you can turn it off in Settings. The history of recent folders is off until you turn it on, and you can clear it in Settings.
- **It was called Klasör Geçiş** up to version 0.6.0. Install HopFolder over it; your favorites and settings stay.

## Help and contributing

[Report a problem or suggest something](https://github.com/inceof/hopfolder/issues). Please add your Windows version and the app you were using, and remove private folder names from screenshots.

HopFolder is written in C# with .NET 10 and WinForms. The [technical guide](docs/TECHNICAL.md) covers building, tests and local data.

If HopFolder saves you time, a star helps other people find it.

[MIT license](LICENSE) · [Third-party licenses](THIRD-PARTY-NOTICES.md)

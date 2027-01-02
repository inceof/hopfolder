# Technical reference / Teknik rehber

[Back to the project / Projeye dön](../README.md)

## English

### Installation and removal

The published preview installer installs for the current Windows user without administrator rights at %LOCALAPPDATA%\Programs\HopFolder. Desktop shortcut and startup tasks are optional. To uninstall, exit the app from the notification area and use Windows Settings > Apps. Preferences are retained. Exit the portable app before moving its folder. Extract the entire portable ZIP and keep its license notices.

HopFolder was called Klasör Geçiş (KlasorGecis) up to v0.6.0. Setup recognizes that installation and upgrades it in its own folder: it replaces the old program file and Start menu entries, points an existing startup entry to the new file and renames the desktop shortcut if there is one. Preferences are neither moved nor copied; someone who already has `%LOCALAPPDATA%\KlasorGecis` keeps using it. Both versions share one single-instance lock, so they never run side by side.

The installer language and saved application language are independent. Choose the application language in Settings > Application language. Arabic uses right-to-left layout; folder names and paths are unchanged. From v0.6.0 on, the first start of a new profile uses the Windows display language when it is one of the six supported languages, otherwise English. Existing profiles keep their language (Turkish by default).

### Build and validation
To build on Windows, install .NET SDK 10.0.300 and run `./build.ps1` in PowerShell.
The current source targets .NET runtime **10.0.16** independently of that SDK.
The v0.8.0, v0.7.0, v0.6.0 and v0.5.5 downloads contain the same runtime; the older v0.5.4 downloads contain **10.0.15** and v0.5.0 **10.0.8**.
To validate a new local candidate without overwriting release files, use a new
absolute direct child of the project's existing `verification` directory:

```powershell
.\build.ps1 -CandidateRoot "$PWD\verification\K3-runtime-build-10.0.16 Example"
```

An existing candidate, source/release path, or checksum-mode combination is
rejected. Candidate app/test publishes, intermediates, logs and manifest stay
under that directory. The script runs the regressions once on the targeted
self-contained runtime and checks the runtime/host packs, bundle and notices.
Without CandidateRoot, it runs the self-contained rule/checksum checks and produces
`release/win-x64/HopFolder.exe`. Building the six-language installer additionally
requires Inno Setup 6; compile `installer/HopFolder.iss` after building the EXE.

Custom file pickers, elevated targets, real network shares and mixed-DPI setups
may behave differently. Controlled Windows Sandbox install/reinstall/uninstall
and 0.4.0-to-0.5.0 upgrade checks passed; an upgrade from the published 0.5.0
setup to 0.5.4 and from a running 0.5.4 to 0.5.5 passed as well,
as did upgrades from a running 0.5.5 and a running 0.5.4 to 0.6.0, and from a running 0.6.0, 0.5.5 and 0.5.4 to 0.7.0
and from a running 0.7.0, 0.6.0, 0.5.5 and 0.5.4 to 0.8.0. When the app
is running, setup closes it, which can take about 30 seconds. From v0.8.0 on, a silent
setup (`/VERYSILENT` or `/SILENT`) starts it again if it was running before. The final notice-only 0.5.0 setup rebuild
was checked by extracting and matching its files. Visual installer, physical
device/accessibility and native-speaker translation review remain unvalidated. See the Turkish development
instructions below for test commands. Source code is [MIT licensed](../LICENSE);
third-party installer translation credits remain in `installer/Languages`.

### Separate profile and startup

```powershell
& .\release\win-x64\HopFolder.exe --profile-dir 'D:\Özel Profil\HopFolder'
```

The absolute directory holds preferences and local diagnostics. An unwritable
profile is rejected without switching to another directory or moving existing data.
Only one instance runs per user session, even with separate profiles.

**Start with Windows** preserves this explicit profile;
the default profile keeps the EXE-only command. Startup remains off by default
and does not bypass UAC. There is one per-user startup value: enabling it from
another profile replaces that value. Disabling preserves entries belonging to
another EXE or profile. Uninstall source recognizes only this installation's
EXE with its valid optional profile argument. From v0.6.0 on, setup keeps the user's
choice during an upgrade: it does not restore a startup entry or desktop shortcut the user
removed, and offers the startup task only while it is off. When v0.7.0 or later replaces
v0.6.0 or earlier, it points both to `HopFolder.exe` and keeps the profile argument.

This applies from v0.5.4 on. The older v0.5.0 downloads save only the EXE path
for startup and do not preserve an explicit profile there.

### Privacy and local data

Preferences and diagnostic logs are stored locally in `%LOCALAPPDATA%\HopFolder` (`%LOCALAPPDATA%\KlasorGecis` for users of v0.6.0 or earlier). Folder history is optional and disabled by default. When enabled, it stores recently used folder paths, the associated application identity and timestamps. History can be cleared from Settings.

From v0.8.0 on, the app asks GitHub at most once a day whether a newer release exists (`api.github.com/repos/inceof/hopfolder/releases`). This is its only internet access. The request contains the program name and no version, folder or user data; as with any connection, GitHub sees the IP address. A failed request is tried again after an hour or at the next start. Nothing is asked while the preference file cannot be read. The time and the newest version found are kept in `update.json` beside the preferences. A new version is announced once and offered in the tray menu and in Settings; the app only opens its download page and never downloads or installs anything. Turn it off in Settings > Tell me about new versions.

Review logs and screenshots before attaching them to an issue; remove personal paths and confidential information.

### Development, feedback and license

Build and test commands are included in the Turkish development section below. Live tests use the mouse and focus and create controlled Explorer windows; exit the running app first and run live groups one at a time.

[GitHub Actions](https://github.com/inceof/hopfolder/actions) builds on Windows using SDK 10.0.300, runs rule tests and PowerShell 7/5.1 checksum checks, and retains portable artifacts with license notices for seven days. Native UI and installer acceptance are separate checks.

[Report a bug or suggest an improvement](https://github.com/inceof/hopfolder/issues). Include the app and Windows versions, target application, interface language, expected behavior and steps to reproduce. Contributions are welcome; describe the change and relevant validation in your pull request.

The application source is [MIT licensed](../LICENSE). Bundled components retain their own licenses; see [third-party notices](../THIRD-PARTY-NOTICES.md), `licenses/` and the installer translation credits in `installer/Languages/`.

## Türkçe

## Kaynaktan derleme

Windows x64 ve **.NET SDK 10.0.300** gerekir (`global.json`). Proje klasöründe PowerShell açın:

```powershell
.\build.ps1
```

Güncel kaynak runtime hedefi **10.0.16**, derleme SDK'sı **10.0.300**'dür.
v0.8.0, v0.7.0, v0.6.0 ve v0.5.5 indirmeleri aynı runtime'ı, eski v0.5.4 indirmeleri **10.0.15**, v0.5.0 indirmeleri **10.0.8** sürümünü içerir. Release dosyalarını koruyarak yerel aday üretmek için:

```powershell
.\build.ps1 -CandidateRoot "$PWD\verification\K3-runtime-build-10.0.16 Example"
```

Yeni, tam yol `verification` klasörünün doğrudan altında olmalıdır. Mevcut
aday veya kaynak/release yolu reddedilir; checksum kipleriyle birleştirilemez.
App/test yayınları, ara çıktılar, loglar ve aday manifesti burada oluşur.
Regresyonlar hedef self-contained runtime üzerinde bir kez çalışır; runtime,
WindowsDesktop, host, gömülü bundle ve bildirimler doğrulanır. Bu yerel aday
kontrolüdür; GUI, installer ve yayın kabulü değildir.

CandidateRoot verilmezse betik SC kural/regresyon ve SHA-256 kontrollerini çalıştırır ve .NET çalışma
zamanını içeren taşınabilir `release\win-x64\HopFolder.exe` üretir.
Kaynak klasörünün adı ve konumu sabit değildir. GUI testleri otomatik başlamaz.

Kurulum dosyası için önce yukarıdaki EXE'yi derleyin; ardından **Inno Setup 6** ile:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" .\installer\HopFolder.iss
```

Derleyici farklı konumdaysa komuttaki ISCC.exe yolunu değiştirin.
Setup `release\setup` altında oluşur; mevcut kullanıcıya kurulur.
v0.8.0'dan itibaren sessiz kurulum (`/VERYSILENT` veya `/SILENT`), önceden çalışan programı yeniden açar.
Derlenmiş EXE ve setup dosyaları kaynak deposunun dışında tutulur.

## Testler ve sınırlar

```powershell
dotnet build .\tests\HopFolder.Tests\HopFolder.Tests.csproj -c Release
dotnet run --project .\tests\HopFolder.Tests\HopFolder.Tests.csproj -c Release --no-build
```

Yalnız bazı kural grupları için `HOPFOLDER_TEST_GROUPS` (virgülle ayrılmış grup adları,
ör. `DialogTests,FavoriteTests`) verilebilir; değişken tanımlı değilse hepsi çalışır.

Canlı testler için çalışan HopFolder örneğini kapatın; aşağıdaki komutu ayrı
çalıştırın. Test fareyi ve odağı kullanır, kontrollü Explorer pencereleri oluşturur.
Canlı test gruplarını aynı anda çalıştırmayın.

```powershell
$test = '.\tests\HopFolder.Tests\bin\Release\net10.0-windows\HopFolder.Tests.exe'
Start-Process -FilePath $test -ArgumentList '--source-suite --out verification\sources.json' -Wait
```

Standart Windows Aç/Kaydet pencereleri hedeflenir. Özel dosya seçiciler, sanal
klasörler ve yönetici yetkili uygulamalar farklı davranabilir. Gerçek UNC,
fiziksel karma DPI, ekran okuyucu ve kurulum/yükseltme/kaldırma kabulü tüm
senaryolar için doğrulanmış değildir. Hata bildirirken Windows sürümünüzü,
hedef uygulamayı ve yeniden üretme adımlarını belirtin; kişisel dosya yollarını
ve gizli bilgileri paylaşmadan önce çıkarın.

## Gizlilik, veri ve lisans

Tercihler `%LOCALAPPDATA%\HopFolder` altında saklanır. v0.6.0 veya öncesini (Klasör Geçiş) kullanmış olanlarda
`%LOCALAPPDATA%\KlasorGecis` klasörü kullanılmaya devam eder; dosyalar taşınmaz. İzin verilirse son
klasörler, ilgili uygulama kimliği ve zaman bilgisi kaydedilir; dosya adları ve yazılan metinler geçmişe
eklenmez. Tanılama kaydı da bu klasördedir.

v0.8.0'dan itibaren uygulama günde en çok bir kez GitHub'a yeni sürüm olup olmadığını sorar (`api.github.com/repos/inceof/hopfolder/releases`). Tek internet erişimi budur. İstekte yalnız program adı bulunur; sürüm, klasör ve kullanıcı bilgisi yoktur. Her bağlantıda olduğu gibi GitHub IP adresini görür. Başarısız istek bir saat sonra ya da sonraki açılışta yinelenir. Tercih dosyası okunamıyorsa hiç sorulmaz. Son denetim zamanı ve bulunan sürüm, tercihlerin yanındaki `update.json` dosyasındadır. Yeni sürüm bir kez bildirilir, simge menüsünde ve Ayarlar'da sunulur; uygulama yalnız indirme sayfasını açar, hiçbir şey indirmez ve kurmaz. Ayarlar > Yeni sürüm çıkınca haber ver ile kapatılır.

Geçmiş varsayılan olarak kapalıdır ve Ayarlar'dan temizlenebilir. Günlük veya ekran görüntüsü paylaşmadan önce kişisel yolları ve gizli bilgileri çıkarın.

Bu projenin kaynak kodu [MIT lisansı](../LICENSE) ile sunulur.
.NET ve derleme araçlarının lisansları kendi bileşenlerine aittir.
Katkılar ve hata bildirimleri memnuniyetle karşılanır.

[Hata bildirin veya geliştirme önerin](https://github.com/inceof/hopfolder/issues). Uygulama ve Windows sürümünü, hedef programı, arayüz dilini, beklediğiniz davranışı ve tekrar adımlarını belirtin. Pull request açıklamasında değişikliği ve ilgili doğrulamayı yazın.

Dağıtımlardaki `LICENSE`, `THIRD-PARTY-NOTICES.md` ve `licenses/` dosyalarını taşınabilir EXE ile birlikte saklayın.

## Otomatik kontroller

GitHub Actions her değişiklikte Windows derlemesini ve mevcut testleri çalıştırır.
SDK 10.0.300 ve PowerShell 7/5.1 dosya özeti kontrolleri kullanılır; lisansları içeren taşınabilir çıktılar yedi gün saklanır. GUI/kurulum testleri bu akışa dahil değildir.

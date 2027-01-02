<h1 align="center">
  <img src="docs/images/icon.png" alt="" width="72"><br>
  HopFolder
</h1>

<p align="center"><strong>Klasörünüz zaten açık. Farklı Kaydet penceresinden tek hamlede ona geçin.</strong></p>

<p align="center">
HopFolder, Windows için küçük ve ücretsiz bir programdır. Aç ya da Kaydet penceresi yanlış yerde açılınca<br>
<kbd>Ctrl</kbd>+<kbd>G</kbd>'ye basın; pencere, Dosya Gezgini'nde açık olan klasörünüze geçer.
</p>

<p align="center">
  <a href="https://github.com/inceof/hopfolder/releases/download/v0.8.0/HopFolder_Setup_0.8.0_x64.exe"><img src="https://img.shields.io/badge/Windows_i%C3%A7in_indir-v0.8.0_%C3%B6n_s%C3%BCr%C3%BCm-008c76?style=for-the-badge" alt="HopFolder v0.8.0 ön sürümünü Windows için indir"></a>
</p>

<p align="center">Evde ve işte ücretsiz · Açık kaynak · Yönetici izni gerekmez · <a href="README.md">English</a></p>

<p align="center">
  <img src="docs/images/demo-tr.webp" alt="Ekran kaydı: Dosya Gezgini'nde bir klasör açık, Farklı Kaydet penceresi başka bir klasörde açılıyor, Ctrl+G onu açık klasöre götürüyor ve dosya adı yerinde kalıyor" width="100%">
</p>

<p align="center"><sub>Örnek klasörlerle alınmış gerçek ekran kaydıdır; açıklamalar sonradan eklendi.</sub></p>

## Ne işe yarar

Bir proje klasöründe çalışıyorsunuz. Başka bir programda dosya kaydedeceksiniz ve Farklı Kaydet penceresi Belgeler'de açılıyor. Aynı klasörlere yeniden tek tek giriyorsunuz; üstelik günde birkaç kez.

HopFolder bu pencereye küçük bir satır ekler. Tek tıkla ya da <kbd>Ctrl</kbd>+<kbd>G</kbd> ile doğru klasöre geçersiniz. Yazdığınız dosya adı yerinde kalır.

<p align="center">
  <img src="docs/images/bar-tr.png" alt="Farklı Kaydet penceresinin altında üç klasörlü HopFolder satırı ve açık menüsü" width="700">
</p>

- **Üç klasör, tek tık uzağınızda.** Dosya Gezgini'nde son baktığınız klasör, açık olan bir başka klasör ya da sekme ve ilk favoriniz.
- **Geri kalanı tek menüde.** Diğer açık klasörler ve sekmeler, favorileriniz ve bu özelliği etkinleştirdiyseniz son klasörler.
- **Geri dön.** Geçişten sonra tek düğme, pencereyi önceki klasörüne götürür.
- **Dosya Gezgini kapalıyken de çalışır.** Ayarlar'dan favori ekleyin; satırda görünürler, tıklayıp geçersiniz.
- **İsterseniz otomatik.** Dosya Gezgini'nde bir klasöre bakıp 30 saniye içinde doğrudan geri dönün, pencere o klasöre geçmiş olsun. Siz açana kadar kapalıdır.
- **Size uyar.** Açık ve koyu mod, kendi kısayolunuz ve altı dil: English, Türkçe, 中文（简体）, हिन्दी, Español, العربية.

<a name="download-tr"></a>

## İndir

| | |
| --- | --- |
| **Kurulum** (önerilen) | [HopFolder_Setup_0.8.0_x64.exe](https://github.com/inceof/hopfolder/releases/download/v0.8.0/HopFolder_Setup_0.8.0_x64.exe) |
| **Taşınabilir**: bütün dosyaları çıkarın, `HopFolder.exe` dosyasını çalıştırın | [HopFolder-0.8.0-win-x64-portable.zip](https://github.com/inceof/hopfolder/releases/download/v0.8.0/HopFolder-0.8.0-win-x64-portable.zip) |

64 bit Windows 10 ve 11 içindir; şimdiye kadar Windows 11'de denendi. Ayrıca bir şey kurmanız gerekmez.

**Windows mavi bir “Windows kişisel bilgisayarınızı korudu” uyarısı gösterebilir.** HopFolder henüz dijital olarak imzalı değil; bu yüzden Windows, programın yayımcısını tanımıyor. Dosyayı bu sayfadan indirdiyseniz **Ek bilgi**'yi, sonra **Yine de çalıştır**'ı seçin. İsterseniz önce dosyayı yayımlanan [SHA-256 sağlama değerleriyle](https://github.com/inceof/hopfolder/releases/download/v0.8.0/SHA256SUMS.txt) karşılaştırın ya da [kendiniz derleyin](docs/TECHNICAL.md#türkçe).

## İlk adımlar

1. HopFolder'ı çalıştırın. Simgesi saatin yanında, bazen **^** okunun arkasında durur.
2. Dosya Gezgini'nde bir klasör açın.
3. Herhangi bir programda **Farklı Kaydet** ya da **Aç** deyin.
4. <kbd>Ctrl</kbd>+<kbd>G</kbd>'ye basın ya da satırdaki bir klasöre tıklayın.

Favori eklemek, kısayolu ya da dili değiştirmek için simgeye sağ tıklayıp **Ayarlar**'ı seçin.

## HopFolder, QuickSwitch, Listary: hangisi?

Aynı sorunu çözen başka programlar da var; biri size daha uygun olabilir.

| | HopFolder | [QuickSwitch](https://github.com/JoyHak/QuickSwitch) | [Listary](https://www.listary.com/) |
| --- | --- | --- | --- |
| Klasör seçimi | Penceredeki satır ya da <kbd>Ctrl</kbd>+<kbd>G</kbd> | Menü, <kbd>Ctrl</kbd>+<kbd>Q</kbd> | Önerili arama kutusu, <kbd>Ctrl</kbd>+<kbd>G</kbd> |
| Klasörleri nereden okur | Dosya Gezgini | Dosya Gezgini, Directory Opus, Total Commander, XYplorer | Dosya Gezgini, Directory Opus, Total Commander, XYplorer ve başkaları |
| Ayrıca | Geri dönme düğmesi | Sabitlenen ve panodaki klasörler, çok sayıda seçenek | Dosya arama ve program başlatma |
| Lisans | Ücretsiz, MIT | Ücretsiz, GPL-3.0 | Kişisel kullanımda ücretsiz, işte ücretli |

Üçünde de favoriler ve otomatik geçiş var. Başka bir dosya yöneticisi kullanıyorsanız **QuickSwitch** ya da **Listary**'yi, bütün dosyalarınızda arama da yapmak istiyorsanız **Listary**'yi seçin. Dosya Gezgini kullanıyor ve klasörlerinizi menüsüz, aramasız, göz önünde istiyorsanız **HopFolder** size göre.

<sub>Bilgiler Aralık 2026'da projelerin kendi sayfalarından alındı. Değişen bir şey varsa <a href="https://github.com/inceof/hopfolder/issues">bize yazın</a>.</sub>

## Bilmeniz gerekenler

- **Bu bir ön sürüm.** Windows'un standart Aç, Kaydet ve Klasör Seç pencerelerinde çalışır. Bazı programlar kendi dosya penceresini çizer; HopFolder orada görünmez.
- **Yönetici olarak çalışan programlar** için HopFolder'ın da yönetici olarak çalışması gerekir. Ayarlar'dan böyle yeniden başlatabilirsiniz.
- **Henüz yeterince denenmedi:** Türkçe dışındaki Windows, yönetici olarak çalışan programlar, ağ klasörleri ve farklı ölçekli birden çok ekran.
- **Verileriniz bilgisayarınızda kalır.** HopFolder internete yalnız bir iş için bağlanır: günde bir kez GitHub'a yeni sürüm olup olmadığını sorar. Siz ve klasörleriniz hakkında bir şey göndermez; Ayarlar'dan kapatabilirsiniz. Son klasörler geçmişi siz açana kadar kapalıdır; Ayarlar'dan temizleyebilirsiniz.
- **0.6.0 sürümüne kadar adı Klasör Geçiş'ti.** HopFolder'ı üzerine kurun; favorileriniz ve ayarlarınız kalır.

## Yardım ve katkı

[Sorun bildirin ya da öneride bulunun](https://github.com/inceof/hopfolder/issues). Windows sürümünüzü ve kullandığınız programı yazın, ekran görüntülerinden özel klasör adlarını çıkarın.

HopFolder, .NET 10 ve WinForms ile C# dilinde yazıldı. Derleme, testler ve yerel veriler [teknik rehberde](docs/TECHNICAL.md#türkçe) anlatılır.

HopFolder size zaman kazandırıyorsa yıldız vermeniz başkalarının da onu bulmasını kolaylaştırır.

[MIT lisansı](LICENSE) · [Üçüncü taraf lisansları](THIRD-PARTY-NOTICES.md)

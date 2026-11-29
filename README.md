# mountain-game (geçici ad)

Unity 6000.6.11f1 ve URP ile yapılan bir açık dağ kayak oyunu. Dağın her yanında dolaşabilir, kayak ya da
snowboard yapabilir, yürüyebilir, liftlere binebilir ve dağın eteğindeki çarşıda vakit geçirebilirsin.
Hedef platformlar PC, tarayıcı ve iPhone. Telefon desteği henüz yok.

**Yapay zekâ notu:** Kodun büyük kısmı, yazarın yönlendirmesi ve incelemesi altında yapay zekâ (Claude ve
Antigravity) yardımıyla yazıldı.

## Ekran Görüntüleri

| Pistte Kayak | Çarşı ve Canlı Botlar |
|---|---|
| ![Pistte kayak](Screenshots/Zirve-run.png) | ![Çarşı](Screenshots/Zirve-village.png) |

| Harita ve Doğu Heli-Ski Dağı | Speed Riding Kanadı |
|---|---|
| ![Harita](Screenshots/Zirve-map.png) | ![Speed riding](Screenshots/Zirve-wing.png) |

| Kumarhane İç Mekânı | Atla Gezinti |
|---|---|
| ![Kumarhane](Screenshots/Zirve-play-room.png) | ![At](Screenshots/Zirve-horse.png) |

## Haritalar

- **Zirve Dağı:** her yöne inilebilen tek bir zirve. 14 pist ve bağlantı yolu, 8 lift ve doğuda pistsiz
  **heli-ski dağı** (toz kar, kulvarlar ve Vadi Telesiyej'e inen açık çanak). Snow Park (atlama rampaları,
  raylar, halfpipe) bu haritada.
- **Bansko:** Bulgaristan'daki Bansko'dan esinlenen stilize bir harita. Gerçek pist adlarını kullanır ama
  **ölçekli değildir**, bir ölçüm ya da resmi pist haritası değildir. 16 pist ve bağlantı yolu, 12 lift ve
  doğuda pistsiz **heli-ski dağı**.

Haritalar arasında açılır haritadaki (M) düğmeyle geçilir.

## Özellikler

**Hareket ve sporlar**
- Yürüme, koşma, dik yokuşta batonla tırmanma ve kayakta **balık kılçığı (herringbone)** V-açılı tırmanış
- Kayak ve snowboard: gerçek zemin teması, bacak süspansiyonu, sabit kemik uzunluklu menteşe dizler,
  üst gövde bükülmesi/baton dikme/ağırlık kaydırma, carving, frenleme, hafif yana kayma, zıplama
- Havada dönüş, takla ve tutuş; numaralar puan kazandırır. Yerinde zıplayıp dönmek ya da takla atmak puan vermez.
- Park raylarında kayma (hizalı giriş ve doğal çıkış)
- Kızak, at (eğim duyarlı adeta, tırıs, eşkin, dörtnal), speed riding kanadı (dalış/süzülme/stall fiziği),
  doğu pistsiz dağlarına heli-ski ve toz kar etkisi
- ATV, araba, kar motoru (kar tutuşuna uygun ivme, fren ve engel çarpışma kontrolü)
- Kayak ve snowboard'u elde ya da sırtta taşıma
- Düşme animasyonu; düşünce kayak ve batonlar ayrılır, yüksekten düşüş tüm modlarda denetlenir

**Liftler**
- Beş tür: kapalı kabinli teleferik, telesiyej, T-bar, tabak lifti, ip lifti
- Taşıyıcılar istasyonlarda yavaşlayıp dönüyor; sıradaki gelene kadar beklenir
- Telesiyejde güvenlik barı, ayaklık ve kayak askısı; teleferikte sürgülü kapılar
- Yolculuğu içeriden ya da dışarıdan izleme, etrafa bakma, hızlandırma ya da ışınlanma
- Asılı liftlerin alçak kısımları çitle çevrili

**Dünya**
- Dört gün zamanı (gün doğumu, gündüz, gün batımı, gece) ve beş hava durumu (açık, bulutlu, kar yağışlı,
  tipi, sisli). Hava, rüzgârı ve karın sürtünmesini de etkiler.
- Gece aydınlatmalı pistler, güneş parlaması (lens flare)
- Kayak, ayak, tekerlek ve nal izleri; savrulan kar; çarpınca eğilen bayraklar
- Pist kapıları, kavşak tabelaları, tıklayınca ışınlanılan açılır harita
- Kayak alanının sınırında güvenlik ağı; ötesinde yalnızca manzara
- Pistlerde kayan, çarşıda yürüyen, oturan ve liftlere binmiş başka insanlar. Oyuncu içlerinden geçebilir,
  konuşulmaz; ama botlar binaların, direklerin, bankların ve engellerin etrafından dolanır.

**Çarşı**
- Kafe, büfe, bar ve kayak dükkânı; banklara, kafe masalarına ve ateş başına oturma
- Dükkândan kıyafet renk takımı alma, erkek ve kadın karakter
- Esprili isimli dükkân cepheleri, buz pisti, saat kulesi
- İçine girilebilen kumarhane: dört farklı slot makinesi, tek sıfırlı rulet, blackjack, üç rakipli
  Texas Hold'em, fiş alınan kasa, koltuğa içki getiren garson
- İçecek, atıştırma ve sigara hareketleri. Yetişkinlere yönelik içerik yalnızca kumar, alkol ve sigaradır.

**Kumarhanede yalnızca oyun parası vardır.** Gerçek parayla satın alınamaz ve paraya çevrilemez. Oyun parası
numara yaparak kazanılır (puanın onda biri).

Modeller, dokular ve sesler kodla üretilir.

## Çalıştırma

1. Projeyi Unity Hub'dan Unity **6000.6.11f1** ile aç.
2. Menüden **Mountain → Build All Maps** komutunu çalıştır. Bu komut `Assets/Game/Zirve.unity` ve
   `Assets/Game/Bansko.unity` sahnelerini oluşturur.
3. `Assets/Game/Zirve.unity` sahnesini aç ve **Play**'e bas.
4. Oyunda **H** kontrolleri, **M** haritayı açar.

Sahneler ve `Assets/Game/Generated` klasörü git'e eklenmez; her zaman koddan yeniden üretilir. Yeniden
üretmek, sahnede elle yapılan değişiklikleri siler.

## Kontroller

### Klavye ve fare

| Tuş | İşlev |
|---|---|
| W A S D veya ok tuşları | Hareket ve yönlendirme |
| Shift | Koş; atla dörtnal; liftte ve helikopterde hızlandır |
| Boşluk | Zıpla; raydan ayrıl; oturduğun yerden kalk |
| **Kayakta:** W / S | Düşük hızda it, hız artınca çömel / frenle |
| **Kayakta:** A, D | Carving dönüş; rayda kayağı ya da board'u çevir |
| **Havada:** A, D | Dönüş |
| **Havada:** Shift + W / S | Takla |
| **Havada:** Q | Tutuş |
| E / B | Kayak / snowboard giy, çıkar |
| N | Çıkarılan takımı elde ya da sırtta taşı |
| V / X / Y | ATV / araba / kar motoru |
| L / P | Kızak / at |
| O | Speed riding kanadı (kayak takılıyken) |
| **Kanatla:** | Hız yeterliyken Boşluk ile havalan; A, D dön; W alçal; S frenle ve süzül |
| F | Lifte bin ya da vazgeç; çarşıda kullan, otur; helikoptere bin |
| Z | Lift ile ışınlan; lifti ya da helikopter uçuşunu atla |
| P (liftte) | İçeriden ya da dışarıdan görünüm |
| 1 – 9 | İlk dokuz istasyona ışınlan (diğerleri için harita) |
| R | Son istasyona dön (puanı sıfırlar) |
| M | Harita |
| Fare: sol ya da sağ tuşla sürükle | Kamerayı döndür |
| Fare tekerleği / C | Yaklaş, uzaklaş / kamerayı ortala |
| T / G | Gün zamanı / hava durumu |
| K | Karakter değiştir |
| J / U | İçki / sigara (yürürken ya da otururken) |
| H / Esc | Kontrol listesi / açık pencereyi kapat |

Kayak, araç ya da at yalnızca yerdeyken ve neredeyse dururken değiştirilebilir. Kapalı mekânda giyilmez ve
binilmez.

### Oyun kolu

Koddaki eşlemedir; gerçek bir oyun koluyla PC ve tarayıcıda henüz doğrulanmadı.

| Tuş (Xbox adlarıyla) | İşlev |
|---|---|
| Sol çubuk | Yönlendirme ve ileri, geri |
| RT / LT | Gaz, ileri / fren, geri |
| LB | Koş, havada takla için basılı tut, liftte hızlandır |
| RB | Tutuş |
| A / X / Y | Zıpla / kayak / snowboard |
| B | Lifte bin, çarşıda kullan |
| D-pad aşağı / sol / sağ / yukarı | Takımı taşı / ATV / kar motoru / araba |
| Sağ çubuk, basınca | Kamera, ortalama |
| Sol çubuğa basma | Lift ile ışınlan |
| Back (Select) | Son istasyona dön |
| Start | Haritayı aç, kapat; açık pencereyi kapatır |

Haritada yer seçmek ve dükkân ya da kumarhane düğmeleri için fare gerekir. At, kızak, kanat, hareketler,
hava, saat ve yardım için oyun kolu tuşu yoktur.

## Klasörler

| Yer | İçerik |
|---|---|
| `Assets/Game/Scripts/Player` | Hareket motoru, hareket biçimleri, kayak ve araç fiziği, numaralar |
| `Assets/Game/Scripts/Character` | Duruş hesabı, animasyon, kayak biçimi, karakter ve kıyafet, at görünümü |
| `Assets/Game/Scripts/World` | Dağın şekli, harita tanımları, istasyonlar, gökyüzü ve hava, ışık, bayraklar |
| `Assets/Game/Scripts/Lifts`, `Park` | Liftler, çitler, raylar |
| `Assets/Game/Scripts/Air` | Speed riding kanadı, heli-ski |
| `Assets/Game/Scripts/Village`, `Casino` | Çarşıda etkileşim, cüzdan, oyun kuralları, kumarhane masaları |
| `Assets/Game/Scripts/Npc` | Diğer insanlar |
| `Assets/Game/Scripts/Effects`, `UI`, `Input`, `Cam` | İzler ve sesler, arayüz ve harita, girdi, kamera |
| `Assets/Game/Editor` | Sahneleri koddan kuran araçlar |
| `Assets/Game/Shaders` | Kar, gökyüzü, lamba, tabela yazısı |
| `Assets/Game/Tests` | EditMode birim testleri |
| `Tools/PlayTests` | Açık Unity'de oyunu betikle süren denemeler |
| `Screenshots` | Güncel sürümde alınan 8 ekran görüntüsü |
| `docs` | Görev dökümü |

Yapılmamış işler: [YAPILACAKLAR.md](YAPILACAKLAR.md). İstek istek durum:
[docs/GOREV-DOKUMU.md](docs/GOREV-DOKUMU.md).

## Testler ve Derleme

### EditMode testleri

Unity'de **Window → General → Test Runner → EditMode → Run All**. **321 EditMode testi** kayak/araç/kanat/at
fiziğini, üst gövde ve balık kılçığı duruşlarını, iki haritayı, pistsiz heli-ski dağını, liftleri, bot engel
kaçınmasını ve kumarhane kurallarını denetler.

### macOS ve Web (WebGL) derlemesi

Unity menüsünden **Mountain → Build macOS** (`Builds/macOS/MountainGame.app`) veya **Mountain → Build Web**
(`Builds/Web/`, Gzip + `decompressionFallback`) çalıştırılır.

### Oynanış denemeleri

Unity komut satırı aracı (`unity`) gerekir. Unity açıkken ve denenecek haritanın sahnesi yüklüyken, proje
klasöründe:

```
unity command editor.playmode start --project-path .
unity command script run --file Tools/PlayTests/FullGame.cs --entry FullGame.Pistes --timeout 400 --project-path .
```

Girişler: `Pistes`, `Lifts`, `Tricks`, `Climbing`, `Park` (rayları olan Zirve haritasında), `Extras`,
`Village`, `NewSports`, `Casino`, `Sky`. Her biri metin raporu döndürür; sonuçlar okunarak değerlendirilir.

Belirli bir görünümde ekran görüntüsü almak için:

```
unity command script run --file Tools/PlayTests/Shots.cs --entry Shots.Take --args '["village"]' --project-path .
unity command capture game_view --output-path Screenshots/village.png --project-path .
```

Kodu yeniden derlemeden önce Play modunu durdur.

## Tasarım notları

- **Sahne koddan kurulur.** İki harita aynı kurucularla, farklı harita tanımlarından (`MapDefinition`) üretilir.
- **Dağın yüksekliği tek kaynaktan gelir** (`MountainShape`). Zemin, ağaçlar, liftler, raylar ve harita onu
  kullanır.
- **Saf hesap ayrıdır.** Kayak, araç, kanat ve at hesapları, duruşlar, lift döngüsü, gökyüzü durumu ve kumarhane
  kuralları büyük ölçüde sahneden bağımsız yazıldı; bu sayede test edilebiliyor.
- **Hareket biçimleri** ortak bir arayüz (`ILocomotionMode`) kullanır; gerçek zemin teması, bacak süspansiyonu
  ve yokuş kuralları saf matematik modülleriyle çalışır.
- **Taşıyıcıların yeri zamandan hesaplanır** (`LiftLoop`); istasyonlarda yavaşlama buradan gelir.
- **Çizim yükü:** hareketsiz nesneler büyük parçalar halinde birleştirilir (`StaticMerger`). Uzaktaki insanlar
  hazır duruş modelleri kullanır, en yakındaki en fazla 16 kişi canlı olarak hareket ettirilir.
- **Kayıt:** yalnızca cüzdan ve fişler, seçili karakter ve alınan kıyafetler saklanır (`PlayerPrefs`).

## Bilinen sınırlar

- Oynanış denemeleri klavye yerine betikle komut verir. Oyun hissi ve görüntü kusurları (iç içe geçme gibi)
  elle oynanarak değerlendirilmeli.
- Telefon desteği yok: dokunmatik kontrol yok, iOS derleme modülü kurulu değil, telefonda performans
  ölçülmedi.
- macOS ve WebGL derlemeleri hatasız üretilmiştir; Windows derlemesi alınmamıştır.
- Arayüz Unity'nin IMGUI sistemiyle yapıldı ve yalnızca Türkçe. Ana menü, duraklatma ve ayarlar ekranı yok.
- Oyun kolu desteği kısmi (yukarıdaki tabloya bak).
- Düşme, fiziksel bir gövde benzetimi (ragdoll) değil, hazırlanmış bir animasyondur.
- Ses azdır: rüzgâr, kar, motor, bayrak çarpması ve helikopter. Müzik, çarşı ve kumarhane sesi yok.
- Güneş için lens flare var; gerçek hacimsel ışık hüzmesi yok.
- Snow Park yalnızca Zirve haritasında.
- Çok oyunculu mod yok.

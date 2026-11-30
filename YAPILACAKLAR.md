# Yapılacaklar

Bu dosya **henüz yapılmamış** işlerin tek listesidir. Yapılanlar için [README.md](README.md), istek istek durum
için [docs/GOREV-DOKUMU.md](docs/GOREV-DOKUMU.md).

## Büyük işler

- [x] **ACİL, web sürümünde siyah ekran:** `BuildGames` derleme öncesi hedef platform geçişi + URP
      `m_StripUnusedPostProcessingVariants` kapatılarak çözüldü (`UberPost` 0 → 720 varyant, tarayıcıda
      doğrulandı, `butler` ile itch.io `#2550011` yayına alındı).
- [ ] **Batonlar:** kayarken, özellikle slalomda (art arda dönüşlerde) batonlar arada tuhaf hareketler
      yapıyor. Baton saplama zamanlaması, ellerle birlikte yumuşak geçiş ve batonun gövdeye ya da kara
      girmemesi elle oynayarak incelenip düzeltilmeli.
- [ ] **Düşme şekilleri:** yeni eklemli düşme her seferinde farklı ama görüntüsü hâlâ yeterince iyi değil.
      Daha doğal savrulma ve yuvarlanma, kayakların ve kolların daha gerçekçi davranışı, daha kısa ve çeşitli
      kalkış; hızlı pist düşüşleri uzun sürüyor (yaklaşık 8 sn). Kayaklar üstte kalsa bile yürüyerek kalkılıyor.
      Boşta kalan atın bacakları binicinin hızını izlemeye devam ediyor.
- [ ] **Botların tuhaf davranışları:** botlar arada garip hareket ediyor; oynarken görülen durumlar tek tek
      not edilip düzeltilmeli.
- [ ] **Güvenilir kütüphanelerle hızlandırma:** gerekirse GitHub'daki güvenilir, bakımı süren ve lisansı uygun
      (MIT, Apache gibi) kütüphanelerden yararlanmak; ör. uzaktaki botlar ve ağaçlar için model sadeleştirme
      (LOD) kütüphanesi. Eklenen her kütüphanenin adı, kaynağı ve lisansı projede belirtilmeli; eklemeden
      önce ve sonra kare hızı ölçülmeli.
- [ ] **Takımın kendi forması:** takımın kayak/snowboard forması (renkler, desen, isim ve logo) karaktere
      eklenebilsin. Logo ve isim için takımın izni ve dosyaları gerekiyor.
- [ ] **Diğer platformlarda yayın:** şu an oyun yalnızca itch.io, GitHub ve bilgisayarda (yerel) var.
      Sırayla düşünülecekler: Windows ve Linux sürümü, GitHub Pages, iPhone (App Store / TestFlight),
      Android, Steam.
- [ ] **Kumarhane oyunlarını geliştirmek:** daha gerçek kurallar ve masalar (ör. blackjack'te ikiye katlama ve
      bölme, rulette tek sayılara ve gruplara bahis, pokerde artırma), daha iyi animasyon ve ses,
      yeni oyunlar.
- [ ] **Mekanik kayak simülatörü + kamera tabanlı hareket girdisi (Computer Vision):** Sensörsüz mekanik kayak simülatörü üzerindeki oyuncuyu web kamerasıyla izleyip (MediaPipe Pose / MoveNet ile kalça/omuz eğimi, diz bükülmesi, ağırlık merkezi ve zıplama algılayarak) yerel UDP/WebSocket köprüsü üzerinden `RiderInput` (`Steer`, `Throttle`, `Tuck`, `JumpPressed`) girdisine dönüştürmek.
- [ ] **İstatistikler ekranı:** oyuna ilk başladığımızdan beri toplam ne kazandık ve harcadık (kumarhane dahil),
      toplam ve en yüksek puan, hangi sporda ne kadar zaman ve yol (kayak, snowboard, kızak, at, kanat, araçlar),
      en yüksek hız, en uzun atlayış, düşme sayısı, lift binişleri. Oyunlar arasında kaydedilmeli.
- [ ] **Çok oyunculu (multiplayer) mod:** projede ağ kodu ya da ağ paketi yok.
- [ ] **Daha gerçekçi kumarhane**
  - blackjack'te ikiye katlama, bölme ve sigorta
  - rulette sayıya ve gruplara bahis, fişi masaya yerleştirme
  - pokerde serbest bahis miktarı, artırma ve rakiplerde daha iyi davranış
  - kumarhane sesleri, daha canlı müşteriler ve çalışanlar, daha ayrıntılı iç mekân
  - para her zaman yalnızca oyun parası kalacak
- [ ] **Boğaziçi (BOUN) kayak ve snowboard takımı ürünleri:** bilerek yapılmadı. Takımın adını, logosunu ya da
      tasarımını kullanmadan önce takımdan **izin alınmalı**.
- [ ] **iPhone**
  - dokunmatik kontroller ve parmakla kamera
  - iOS derleme modülünü kurmak
  - telefonda performans ölçümü ve iyileştirme
  - küçük ekrana uygun arayüz
- [ ] **Arayüzü IMGUI'den Unity UI'a taşımak** (gösterge, harita, menüler, kumarhane)
- [ ] **Gerçek hacimsel güneş hüzmeleri:** şu an yalnızca lens flare ve parlama (bloom) var.

## Oyun kolu

- [ ] **PC ve tarayıcıda gerçek bir oyun koluyla doğrulamak**
- [ ] Menülerde kolla gezinmek: haritada yer seçme, dükkân, kafe, kumarhane (şu an fare gerekiyor)
- [ ] Eksik eşlemeler: at, kızak, kanat, içki ve sigara, karakter, saat, hava, yardım ekranı, liftte görünüm,
      yaklaşma ve uzaklaşma
- [ ] Kol takılıyken ekranda kol tuşlarını göstermek

## Arayüz ve oyun yapısı

- [ ] Ana menü ve duraklatma menüsü
- [ ] Ayarlar: ses, kamera hassasiyeti, grafik kalitesi, kamera sarsıntısı
- [ ] Tuşları yeniden atama
- [ ] İkinci dil (İngilizce)
- [ ] Puanı, konumu, saati ve havayı kaydetmek (şu an yalnızca para, karakter ve kıyafet saklanıyor)
- [ ] Oyuna amaç katmak (fikir): görevler, süreli yarışlar, en iyi puanlar

## Ses

- [ ] Müzik, çarşı ve kalabalık sesi, kumarhane sesleri, lift sesleri, ayak sesi

## Gerçekçilik ve görünüm

- [ ] Daha doğal insan hareketi: uzaktaki insanlar hazır duruşlar arasında geçiş yapıyor, lifttekiler hareketsiz
- [ ] Daha iyi ağaç, kaya, karakter, at ve araç modelleri; daha ayrıntılı kar
- [ ] Lifte binerken ve eşya taşırken kalan iç içe geçmeleri elle oynayarak aramak ve düzeltmek
- [ ] Tabak lifti, T-bar ve ip lifti istasyonlarında biniş alanını da kapatmak gerekip gerekmediğine karar
      vermek (şu an yalnızca teleferik ve telesiyej çitli)

## Optimizasyon ve sınama

- [ ] PC, tarayıcı ve telefonda kare hızı ölçümü
- [ ] Gerekirse iz sistemi, ağaçlar ve kalabalık için ek iyileştirme (uzaklığa göre sadeleştirme)
- [ ] Oyunu klavye ve fareyle baştan sona elle sınamak (denemeler betikle komut veriyor)
- [ ] Oynanış denemelerini kendiliğinden geçti ya da kaldı diyecek hale getirmek (şu an metin raporu veriyor)

## Yeni içerik fikirleri

- [ ] **Daha fazla kış sporu:** wingsuit, snowkite, buz pateni (çarşıdaki buz pisti şu an yalnızca görünüm),
      kros kayağı, snowshoe yürüyüşü. Wingsuit ve diğerleri için önce araştırma yapılıp notları yazılmalı.
- [ ] **Daha fazla kıyafet:** şu an renk takımları ve iki karakter var; farklı mont, pantolon, kask, gözlük,
      kayak ve board tasarımları eklenebilir; oyuncu kıyafetini, kayağını ve board'unu oyun içinde seçip
      değiştirebilmeli.
- [ ] **Daha fazla harita:** başka dağlar. Bansko haritasına Snow Park ve ray eklenebilir.

## Yayın ve paylaşım

- [ ] Windows derlemesi almak (macOS ve WebGL derlemeleri hazır)
- [ ] Kalıcı bir oyun adı; Unity'deki varsayılan şirket adını değiştirmek
- [ ] Lisans dosyası eklemek
- [ ] Mağazada yayımlanırsa: kumar, alkol ve sigara içeriği için yaş sınırı; Bansko adı ve gerçek pist
      adlarının kullanımını kontrol etmek

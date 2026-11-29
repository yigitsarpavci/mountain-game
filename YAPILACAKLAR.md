# Yapılacaklar

Bu dosya **henüz yapılmamış** işlerin tek listesidir. Yapılanlar için [README.md](README.md), istek istek durum
için [docs/GOREV-DOKUMU.md](docs/GOREV-DOKUMU.md).

## Büyük işler

- [ ] **Mekanik kayak simülatörü + kamera tabanlı hareket girdisi (Computer Vision):** Sensörsüz mekanik kayak simülatörü üzerindeki oyuncuyu web kamerasıyla izleyip (MediaPipe Pose / MoveNet ile kalça/omuz eğimi, diz bükülmesi, ağırlık merkezi ve zıplama algılayarak) yerel UDP/WebSocket köprüsü üzerinden `RiderInput` (`Steer`, `Throttle`, `Tuck`, `JumpPressed`) girdisine dönüştürmek.
- [ ] **İstatistikler ekranı:** oyuna ilk başladığımızdan beri toplam ne kazandık ve harcadık (kumarhane dahil),
      toplam ve en yüksek puan, hangi sporda ne kadar zaman ve yol (kayak, snowboard, kızak, at, kanat, araçlar),
      en yüksek hız, en uzun atlayış, düşme sayısı, lift binişleri. Oyunlar arasında kaydedilmeli.
- [ ] **Çok oyunculu mod:** projede ağ kodu ya da ağ paketi yok.
- [ ] **Daha gerçekçi kumarhane**
  - blackjack'te ikiye katlama, bölme ve sigorta
  - rulette sayıya ve gruplara bahis, fişi masaya yerleştirme
  - pokerde serbest bahis miktarı, artırma ve rakiplerde daha iyi davranış
  - kumarhane sesleri, daha canlı müşteriler ve çalışanlar, daha ayrıntılı iç mekân
  - poker ekranındaki "REST" düğmesinin adını düzeltmek (düğme "check" yapıyor; Türkçede "rest" tüm parayı
    ortaya koymak anlamında kullanılır)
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
- [ ] Oyun içi kontrol listesinde "1 – 7" yazısını düzeltmek (kod 1 – 9 okuyor); dokuzdan sonraki
      istasyonlar yalnızca haritadan seçilebiliyor
- [ ] Puanı, konumu, saati ve havayı kaydetmek (şu an yalnızca para, karakter ve kıyafet saklanıyor)
- [ ] Oyuna amaç katmak (fikir): görevler, süreli yarışlar, en iyi puanlar

## Ses

- [ ] Müzik, çarşı ve kalabalık sesi, kumarhane sesleri, lift sesleri, ayak sesi

## Gerçekçilik ve görünüm

- [ ] Fiziksel, gerçekçi düşme (eklemli gövde); şu anki düşme hazır bir animasyon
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
      kayak ve board tasarımları eklenebilir.
- [ ] **Daha fazla harita:** başka dağlar. Bansko haritasına Snow Park ve ray eklenebilir.

## Yayın ve paylaşım

- [ ] **GitHub'a yükleme** (beklemede; depoda henüz uzak adres yok)
- [ ] **CV'ye ekleme** (beklemede)
- [ ] İndirilebilir PC sürümü ve tarayıcı sürümü derleyip denemek
- [ ] Kalıcı bir oyun adı; Unity'deki varsayılan şirket adını değiştirmek
- [ ] Lisans dosyası eklemek
- [ ] README için güncel ekran görüntüleri seçmek, `Screenshots` klasöründeki eskileri ayıklamak
- [ ] Mağazada yayımlanırsa: kumar, alkol ve sigara içeriği için yaş sınırı; Bansko adı ve gerçek pist
      adlarının kullanımını kontrol etmek

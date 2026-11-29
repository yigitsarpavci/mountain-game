# Görev dökümü

İsteklerin sırasıyla durum denetimi.

## Nasıl okunmalı

- Denetim **yalnızca kod okunarak** yapıldı. Unity çalıştırılmadı, testler ve oynanış denemeleri bu denetimde
  yeniden koşulmadı.
- **Yapıldı:** isteği karşılayan kod var. Her davranışın doğru çalıştığı anlamına gelmez.
- **Kısmen:** bir bölümü eksik, iş sürüyor ya da isteğin tamamı gösterilemiyor.
- **Yapılmadı:** karşılığı yok.
- **(\*)** işareti: kodda var, elle oynanarak doğrulanmadı. His, görünüm ve "iç içe geçmiyor" türü
  istekler böyledir. İşaretsiz satırlar için de elle sınama yapılmadı.
- Hareket motoru denetim sırasında değiştiriliyordu; hareketle ilgili kanıtlar değişmiş olabilir.

Kısaltmalar: `S/` = `Assets/Game/Scripts/`, `E/` = `Assets/Game/Editor/`, `T/` = `Assets/Game/Tests/`.

## Tablo

| No | İstek | Durum | Kanıt |
|---|---|---|---|
| 1 | Steep benzeri açık dağ oyunu; önce kayak ve yürüme | Yapıldı (\*) | `S/World/MountainShape.cs`, `S/Player/SkiMode.cs`, `WalkMode.cs` |
| 2 | ATV ve araba sonra | Yapıldı (\*) | `S/Player/AtvMode.cs`, `AtvPhysics.cs` |
| 3 | Hava durumu | Yapıldı | `S/World/SkyState.cs` (5 hava), `EnvironmentController.cs` |
| 4 | Düzlükte batonlu ilerleme animasyonu | Yapıldı (\*) | `S/Character/RiderPoser.cs` kayakla baton itişi ve paten adımı; yaya yürüyüşünde baton yalnızca dik tırmanışta |
| 5 | Dönüş mekaniği | Yapıldı (\*) | `S/Player/SkiPhysics.cs` (kant, hıza bağlı dönüş) |
| 6 | W, çömelme dışında hızlandırmasın | Yapıldı (\*) | `S/Player/SkiMode.cs`: düşük hızda itiş, üstünde yalnızca çömelme ile hava direnci azalır |
| 7 | Aerodinamik duruş | Yapıldı (\*) | `S/Player/SkiMode.cs`, `S/Character/RiderPoser.cs` (`Tuck`) |
| 8 | Atlamalarda numaralar | Yapıldı (\*) | `S/Player/TrickTracker.cs`, `SkiMode.cs` (dönüş, takla, tutuş) |
| 9 | Döndürülebilir kamera | Yapıldı | `S/Cam/FollowCamera.cs`, `S/Input/CameraInput.cs` |
| 10 | Günün saati | Yapıldı | `S/World/SkyState.cs` (4 zaman), `S/Input/EnvironmentInput.cs` |
| 11 | Hafif yana kayma kalsın | Yapıldı (\*) | `S/Player/SkiPhysics.cs` (`ApplyEdgeGrip`) |
| 12 | Dönüşte kayaklar kara gömülmesin | Yapıldı (\*) | `S/Character/SkiShape.cs`, `RiderPoser.cs` |
| 13 | Carving iki kayakta birebir simetrik olmasın | Yapıldı (\*) | `S/Character/RiderAnimator.cs` (`CarveL`, `CarveR`); `T/MovementTests.cs` |
| 14 | Hız hissi | Yapıldı (\*) | `S/Cam/FollowCamera.cs` (görüş açısı, sarsıntı), `S/Effects/SpeedStreaks.cs`, `RiderAudio.cs` |
| 15 | Ayak izleri | Yapıldı (\*) | `S/Effects/FootprintTrail.cs`, `SkiEffects.cs` |
| 16 | Eğilen bayraklar | Yapıldı (\*) | `S/World/BendablePole.cs`, `BendableField.cs`; `T/MovementTests.cs` |
| 17 | Bütün dosyalar tek klasörde | Yapıldı | Her şey proje klasöründe; oyun dosyaları `Assets/Game` altında (deneme betikleri `Tools`, URP ayarları `Assets/Settings`) |
| 18 | Gondol ve T-bar | Yapıldı (\*) | `S/Lifts/LiftSystem.cs`, `E/LiftBuilder.cs` |
| 19 | ATV, araba ya da dikte batonla yürüyerek tırmanma | Yapıldı (\*) | `S/Player/WalkMode.cs` (`ShouldClimb`), `AtvPhysics.cs`; `Tools/PlayTests/FullGame.cs` (`Climbing`) |
| 20 | Liftte elle yolculuk (etrafa bakarak) ya da ışınlanma | Yapıldı (\*) | `S/Lifts/LiftSystem.cs`, `S/Input/LiftInput.cs` |
| 21 | Kayak ve snowboard | Yapıldı (\*) | `S/Player/SkiMode.cs`, `SkiSettings.cs` |
| 22 | Daha iyi aydınlatma ve karakter | Yapıldı (\*) | `E/VisualBuilder.cs`, `E/CharacterBuilder.cs`, `Assets/Game/Shaders/Snow.shader` |
| 23 | Pist tabelaları | Yapıldı (\*) | `E/SignBuilder.cs` |
| 24 | Açılabilir harita | Yapıldı | `S/UI/MapView.cs`, `MapData.cs` |
| 25 | Kadın karakter | Yapıldı | `E/CharacterBuilder.cs` ("Erkek", "Kadın"), `S/Character/RiderLook.cs` |
| 26 | Kayağı elde ya da sırtta taşıma | Yapıldı (\*) | `S/Character/RiderAnimator.cs` (`Carry`) |
| 27 | Liftte kendini dışarıdan görme | Yapıldı (\*) | `S/Lifts/LiftSystem.cs`, `S/Input/LiftInput.cs` (P) |
| 28 | Gece aydınlatmalı pistler | Yapıldı (\*) | `S/World/PisteLighting.cs`, `NearbyLamps.cs`, `Shaders/Snow.shader` |
| 29 | Snow park: halfpipe ve raylar | Yapıldı (\*) | `S/World/MountainShape.cs` (`HalfPipe`), `S/Park/RailLayout.cs`; yalnızca Zirve haritasında |
| 30 | Bansko benzeri, liftli ve pistli harita | Yapıldı | `S/World/MapDefinition.cs` (`BanskoMap`): stilize, ölçekli değil |
| 31 | Çarşı: kumarhane, kafe, oturma, dükkânlar, yemek | Yapıldı (\*) | `E/VillageBuilder.cs`, `S/Village/InteractionSystem.cs`, `VillageMenu.cs` |
| 32 | Kayan başka insanlar | Yapıldı (\*) | `S/Npc/NpcCrowd.cs` |
| 33 | Kayaklar raya gömülmesin | Yapıldı (\*) | `S/Character/RiderAnimator.cs` (`RestOnRail`), `SkiShape.cs` |
| 34 | Rayda yan kayma | Yapıldı (\*) | `S/Park/RailLayout.cs` (`SkisMustTurnAcross`), `GrindState.cs` |
| 35 | Doğal frenleme | Yapıldı (\*) | `S/Player/SkiMode.cs`, `SkiPhysics.cs` (`BrakeDeceleration`, `HockeyShare`) |
| 36 | Kesişen pistler | Yapıldı | `S/World/MapDefinition.cs` (serbest çizgiler ve bağlantı yolları) |
| 37 | Daha büyük dağ | Yapıldı | `S/World/MapDefinition.cs` (`Scale = 1.25`) |
| 38 | Daha gerçekçi güneş ve parçacıklar | Yapıldı (\*) | `E/SunBuilder.cs`, `S/Effects/ParticleFactory.cs`, `S/World/EnvironmentController.cs`; hacimsel ışık hüzmesi yok |
| 39 | BOUN takımı ürünleri | Yapılmadı | Bilerek yapılmadı, takım izni gerekiyor; `S/Character/RiderLook.cs` renk takımlarında yok |
| 40 | Dağın her yanına dağılmış tabelalar | Yapıldı (\*) | `E/SignBuilder.cs` (kapılar, kavşaklar, pist boyu işaretleri) |
| 41 | Kar motorları | Yapıldı (\*) | `S/Player/AtvMode.cs`, `AtvPhysics.cs`; `T/MovementTests.cs` |
| 42 | Daha kullanışlı, güzel arayüz | Yapıldı (\*) | `S/UI/UiKit.cs`, `PrototypeHud.cs` (hâlâ IMGUI) |
| 43 | Kıyafet değiştirme | Yapıldı (\*) | `S/Character/RiderLook.cs`, `S/Village/VillageMenu.cs`; yalnızca renk takımları ve karakter |
| 44 | Daha fazla harita | Kısmen | `S/World/MapDefinition.cs`: toplam iki harita (Zirve, Bansko) |
| 45 | Heli-ski | Yapıldı (\*) | `S/Air/HeliSki.cs` |
| 46 | Speed riding | Yapıldı (\*) | `S/Air/GlidePhysics.cs`, `WingVisual.cs` |
| 47 | At binme | Yapıldı (\*) | `S/Player/HorseMode.cs`, `S/Character/HorseVisual.cs` |
| 48 | Gerçekçi düşme ve gövde | Kısmen | `S/Character/BodyTube.cs` (kesintisiz gövde), `RiderPoser.cs` (`Falling`): düşme hazır anahtar pozlu animasyon, ragdoll değil |
| 49 | Optimizasyon | Kısmen | `E/StaticMerger.cs`, `S/Npc/NpcCrowd.cs`; kare hızı ve telefon performansı için ölçüm yok |
| 50 | Tabelalar ve yazılar parlamasın | Yapıldı (\*) | `Assets/Game/Shaders/SignText.shader` ışık alan boya olarak çiziliyor |
| 51 | Daha yavaş kayma | Yapıldı (\*) | `S/Player/SkiSettings.cs` (sürtünme ve hava direnci) |
| 52 | Daha çok ve daha uzun pist | Yapıldı | `S/World/MapDefinition.cs`: Zirve 14, Bansko 16 |
| 53 | Daha çok lift | Yapıldı | `S/World/MapDefinition.cs`: Zirve 8, Bansko 12 |
| 54 | Kumarhane | Yapıldı (\*) | `S/Village/CasinoGames.cs`, `PokerGame.cs`, `S/Casino/` |
| 55 | İçki hareketi | Yapıldı (\*) | `S/Village/Emotes.cs`, `InteractionSystem.cs` (J) |
| 56 | Bansko ek harita olarak (eskisi kalsın) | Yapıldı | `S/World/MapDefinition.cs`, `S/UI/MapView.cs` (haritalar arası geçiş) |
| 57 | Git deposu | Yapıldı | Projede git deposu ve commit geçmişi var |
| 58 | CV'ye ekleme | Yapılmadı | Beklemede; bu proje klasöründe yapılmış bir iş görünmüyor (klasör dışı denetlenmedi) |
| 59 | GitHub'a yükleme | Yapılmadı | Beklemede; depoda uzak adres (remote) tanımlı değil |
| 60 | Oturmalı liftler | Yapıldı (\*) | `S/Lifts/LiftLayout.cs`, `E/LiftBuilder.cs` |
| 61 | Telesiyej, kapalı kabin, ip ve sürükleme tipi liftler | Yapıldı | `S/World/MapDefinition.cs` (`LiftKind`: 5 tür) |
| 62 | Liftler uçlarda yavaşlayıp dönsün; yoksa sıradaki beklensin | Yapıldı (\*) | `S/Lifts/LiftLayout.cs` (`LiftLoop`), `LiftLine.cs` (`Arriving`); `T/WorldTests.cs` |
| 63 | Taşıyıcıların yoluna girilemesin | Yapıldı (\*) | `S/Lifts/LiftFence.cs`, `S/Player/RiderMotor.cs` (`KeepOutOfStations`): asılı liftlerde |
| 64 | Araç, spor ve yürüyüşte daha yavaş, gerçekçi dönüş | Yapıldı (\*) | `S/Player/WalkMode.cs`, `AtvMode.cs`, `HorseMode.cs`, `SkiSettings.cs` |
| 65 | Sigara ve içki hareketleri | Yapıldı (\*) | `S/Village/Emotes.cs`, `S/Effects/SmokeEffects.cs` |
| 66 | Yetişkin içerik yalnızca kumar, alkol, sigara | Yapıldı (\*) | `E/VillageBuilder.cs` tabela metinleri, `S/Village/`: başka yetişkin içeriği görülmedi |
| 67 | Esprili dükkân cepheleri | Yapıldı | `E/VillageBuilder.cs` |
| 68 | Oyun kolu | Kısmen | `S/Input/KeyboardInputReader.cs`, `CameraInput.cs`, `LiftInput.cs`: menüler fare istiyor, bazı işlevlerin tuşu yok, gerçek kolla doğrulanmadı |
| 69 | Yerinde dönüşe puan verilmesin | Yapıldı (\*) | `S/Player/RiderMotor.cs` (`TrickRunUp`); `FullGame.cs` (`Tricks`) |
| 70 | Yerinde dönerken karda iz | Yapıldı (\*) | `S/Effects/SkiEffects.cs` (`Pivot`) |
| 71 | Binme hataları ve istasyonda sert dönüş | Yapıldı (\*) | `S/Lifts/LiftSystem.cs`, `LiftLayout.cs` (`HeadingAt`) |
| 72 | T-bar yalnızca çeksin, havaya kaldırmasın | Yapıldı (\*) | `S/Lifts/LiftSystem.cs` (`Move`: yükseklik karda tutulur) |
| 73 | Telesiyejler çarpışmasın | Yapıldı (\*) | `S/Lifts/LiftLayout.cs`; `T/WorldTests.cs` (liftlerin birbirine ve yere değmemesi) |
| 74 | Nesneler iç içe olmasın, ağaçlar doğal dursun | Yapıldı (\*) | `E/Occupancy.cs`, `E/WorldBuilder.cs` (ağaç kümeleri); çarşı elle yerleştirilmiş |
| 75 | Lift biniş alanlarına girilemesin | Kısmen | `S/Lifts/LiftFence.cs`: yalnızca teleferik ve telesiyej çitli; T-bar, tabak ve ip liftinde çit yok |
| 76 | Daha büyük harita ve geçilmez sınır | Yapıldı (\*) | `S/Player/RiderMotor.cs` (`StayInBounds`), `E/WorldBuilder.cs` (`BuildBoundary`) |
| 77 | Diğer insanların içinden geçilebilsin | Yapıldı | `S/Npc/NpcCrowd.cs`: çarpıştırıcı yok |
| 78 | Daha fazla kış sporu araştırılsın | Kısmen | Kızak, speed riding, heli-ski eklendi (`S/Player/SkiSettings.cs`, `S/Air/`); depoda araştırma notu yok, wingsuit ve diğerleri yok |
| 79 | Daha iyi insanlar (botlar) | Yapıldı (\*) | `S/Npc/NpcCrowd.cs`, `S/Character/Puppet.cs` |
| 80 | Daha iyi gövde ve duman | Yapıldı (\*) | `S/Character/BodyTube.cs`, `S/Effects/SmokeEffects.cs` |
| 81 | Binaların içi dışarıdan görünmesin | Yapıldı (\*) | `S/Cam/FollowCamera.cs` (`OutOfWalls`), `CameraBlocker.cs` |
| 82 | Doğal tabelalar | Yapıldı (\*) | `E/SignBuilder.cs` (ahşap, mat boya) |
| 83 | Kumarhane gerçekçiliği | Kısmen | `E/CasinoBuilder.cs`, `S/Casino/`: temel oyunlar ve animasyonlar var; ses yok, kurallar sade, daha fazlası isteniyor |
| 84 | Telesiyejlerde insanlar | Yapıldı (\*) | `S/Npc/NpcCrowd.cs` (`FillLifts`) |
| 85 | Daha iyi at ve heli-ski | Yapıldı (\*) | `S/Character/HorseVisual.cs`, `S/Air/HeliSki.cs` |
| 86 | Liftteki yolcular düzgün görünsün | Yapıldı (\*) | `S/Npc/NpcCrowd.cs`, `E/NpcBuilder.cs` (hareketsiz oturma ve ayakta duruş modelleri) |
| 87 | Dümdüz yorucu pist olmasın, insan yapımı pist tasarımı | Yapıldı (\*) | `S/World/MapDefinition.cs` (`Link`), `MountainShape.cs` (`Bench`), `Shaders/Snow.shader`; `T/WorldTests.cs` |
| 88 | Daha akıcı insan hareketi (düşük kare hızı gibi olmasın) | Kısmen | `S/Npc/NpcCrowd.cs`: en yakın en fazla 16 kişi canlı; uzaktakiler hazır modeller arasında geçiş yapıyor |
| 89 | Kanat kalkıştan önce takılı olsun ve inilebilsin | Yapıldı (\*) | `S/Air/WingVisual.cs`, `GlidePhysics.cs`; `T/MovementTests.cs` |
| 90 | Daha iyi helikopter grafiği | Yapıldı (\*) | `E/HelicopterBuilder.cs` |
| 91 | At dizginleri | Yapıldı (\*) | `S/Character/HorseReins.cs` |
| 92 | Otururken doğal eller | Yapıldı (\*) | `S/Character/RiderPoser.cs`; `T/MovementTests.cs` (`SeatedHandsRestOnTheThighs`) |
| 93 | Daha büyük çarşı | Yapıldı | `E/VillageBuilder.cs` (`BackStreets`: arka sokaklar, buz pisti, saat kulesi) |
| 94 | Girilebilen kumarhane; farklı slotlar, blackjack, poker, rulet masalarına oturma | Yapıldı (\*) | `E/CasinoBuilder.cs`, `S/Casino/` (4 farklı slot) |
| 95 | Fiş alma ve bozdurma animasyonu, istenince içki | Yapıldı (\*) | `S/Casino/CashierStation.cs`, `CasinoFloor.cs` (garson) |
| 96 | Telesiyejde kayak elde tutulsun | Yapıldı (\*) | `S/Character/RiderAnimator.cs` (`HoldingForLift`); oturunca askıya konuyor |
| 97 | Binerken hiçbir şey iç içe geçmesin | Kısmen | `S/Lifts/LiftSystem.cs`, `S/Character/RiderPoser.cs` düzeltmeleri var; hiç geçme olmadığı koddan gösterilemez, elle oynanarak doğrulanmadı |
| 98 | İp liftinde ip metalin içinden geçmesin | Yapıldı (\*) | `S/Lifts/LiftLayout.cs` (`BesideRope`), `LiftLine.cs`; `T/MovementTests.cs` ipin gövde ve ellere göre yerini denetliyor |
| 99 | Binerken havada yürünmesin | Yapıldı (\*) | `S/Lifts/LiftSystem.cs` (`WalkToChair`: ayaklar karda) |
| 100 | Telesiyej istasyonları kara gömülmesin | Yapıldı (\*) | `S/World/MountainShape.cs` (istasyon zemin düzeltmesi); `T/WorldTests.cs` |
| 101 | Kapalı kabinde oturma düzeltilsin | Yapıldı (\*) | `E/LiftBuilder.cs`, `S/Lifts/LiftSystem.cs` (`StepIntoCabin`); `T/WorldTests.cs` |
| 102 | Telesiyejde ayaklık, güvenlik barı, kayak askısı | Yapıldı (\*) | `E/LiftBuilder.cs`, `S/Lifts/LiftLine.cs` |
| 103 | Çarşı çevresinde "çanak" duvarı olmasın, harita keskin bitmesin | Yapıldı (\*) | `E/BeyondBuilder.cs`, `S/World/MountainShape.cs`; `T/WorldTests.cs` (`NoWallOfSnowStandsRoundTheVillage`) |
| 104 | Gerçek hareket motoru; karakter yere yapışık olmasın | Yapıldı (\*) | `S/Player/RiderMotor.cs`, `GroundContact.cs`, `Uphill.cs`; 321 EditMode testi ve betikli pist turları geçti, klavyeyle son his onayı bekliyor |
| 105 | Birden çok ajan ve Antigravity kullanılsın | Yapıldı | Claude ve Antigravity ile adım adım geliştirildi ve doğrulandı |
| 106 | Heli-ski için iki haritada pistsiz yeni dağ | Yapıldı (\*) | `S/World/HeliMountain.cs`, `MapDefinition.cs`, `WorldBuilder.cs`, `BeyondBuilder.cs`, `MapData.cs`, `SkiEffects.cs`; `T/HeliMountainTests.cs` ve iki haritada heli uçuşu doğrulandı |
| 107 | Her hareketle üst gövde ve tüm vücut parçaları daha canlı hareket etsin | Yapıldı (\*) | `S/Character/RiderPoser.cs`, `RiderAnimator.cs`, `Puppet.cs` (`BodyDynamics`, `Twist`, baton dikme, havada denge, dururken bakınma); `T/BodyMotionTests.cs` |
| 108 | Balık kılçığı (herringbone) V-açılı yokuş tırmanışı | Yapıldı (\*) | `S/Player/SkiMode.cs`, `RiderMotor.cs`, `RiderPoser.cs`, `RiderAnimator.cs`; `T/BodyMotionTests.cs` |
| 109 | Botlar metal, direk, bina ve engellerin içinden geçmesin | Yapıldı (\*) | `S/Npc/NpcObstacles.cs`, `NpcSurvey.cs`, `NpcCrowd.cs`; `T/NpcTests.cs` ve çarşı/pist testleri |
| 110 | Yeni karakter modeli, yeni köy görünümü ve modern arayüz | Yapıldı (\*) | `E/CharacterBuilder.cs`, `E/VillageBuilder.cs`, `S/UI/PrototypeHud.cs`; ekran görüntüleriyle doğrulandı |
| 111 | Gerçekçilik düzeltmeleri (kanat, at, zıplama, dönüş, ray, kar tutuşu, düşme, lift hızı) | Yapıldı (\*) | `GlidePhysics.cs`, `HorseMode.cs`, `WalkMode.cs`, `SkiSettings.cs`, `SkiPhysics.cs`, `GrindState.cs`, `AtvPhysics.cs`, `TrickTracker.cs`, `LiftLayout.cs`, `RiderMotor.cs`; 321 test + oyun turları |
| 112 | Web ve macOS derlemesi | Yapıldı (\*) | `E/BuildGames.cs` (`Mountain/Build macOS`, `Mountain/Build Web`) |
| 113 | İstatistik ekranı (kazanç, puan, spor başına süre/mesafe) | Yapılmadı | `YAPILACAKLAR.md` listesinde (ileride yapılacak) |

## Özet

- **Yapılmadı:** 39 (BOUN ürünleri), 58 (CV, onay bekliyor), 59 (GitHub, onay bekliyor), 113 (istatistik ekranı, todo).
- **Kısmen:** 44, 48, 49, 68, 75, 78, 83, 88, 97.
- Kalan satırlar **Yapıldı**. (\*) işaretlilerin klavye ve fareyle elle oynanarak son his onayından geçmesi gerekiyor.

Eksiklerin iş listesi: [YAPILACAKLAR.md](../YAPILACAKLAR.md).

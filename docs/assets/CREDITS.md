# Varlık kaynak kaydı

## Yerel üretim — Batığın Bekçisi — 24 Aralık 2026

`Assets/DeepDive/Art/Resources/WardenKit/` (model, sekiz malzeme, eklem düzeni) projeye özgü kodla üretildi: `Assets/Editor/P359WardenBuilder.cs`. Sesler çalışırken üretilir: `Assets/DeepDive/Composition/WardenSounds.cs`. Dış model, doku veya ses indirilmedi; lisans yükümlülüğü yok. Ayrıntı: [P359-WRECK-WARDEN-20261224.md](../reports/P359-WRECK-WARDEN-20261224.md).

## Yerel üretim — mercan/kaya/deniz bitkisi kiti — 30 Ekim 2026

`Assets/DeepDive/Art/Resources/ReefKit/` (üç mercan, iki kaya, bir deniz otu grubu) projeye özgü kodla üretildi: `Assets/Editor/P411ReefKitBuilder.cs`. Dış model, doku veya ses indirilmedi/yeniden paketlenmedi; lisans yükümlülüğü yok. Ayrıntı: [P411-REEF-KIT-20261030.md](../reports/P411-REEF-KIT-20261030.md).

## Quaternius Medieval Village MegaKit (Standard, ücretsiz katman) — 26 Ekim 2026

Kaynak: [resmî paket sayfası](https://quaternius.com/packs/medievalvillagemegakit.html); dosya, [OpenGameArt aynasındaki](https://opengameart.org/node/174568) `medieval_village_megakitstandard.zip` (100 MB, 176 model; indirme 18 ve 26 Ekim 2026, kullanıcı onayıyla). Lisans **CC0 1.0** (paket içi `License_Standard.txt`, repoda `LICENSE-Quaternius-MedievalVillage.txt`), atıf zorunlu değil; Quaternius'a teşekkürler. Pro/Source katmanları ücretli olduğu için **alınmadı**; ücretli satın alma yoktur.

Konum: `Assets/DeepDive/Art/MegaKit/`. `Models/` kaynak FBX'ler (176), `Textures/` paketteki 14 temel renk/pürüzlülük dokusu ve 6 normal haritası (Unity için "Normals Godot-Unity" klasöründen), `Materials/` yerel URP/Lit materyalleri (paketteki `MI_*` adlarıyla; `MI_MetalOrnaments` dokusu pakette olmadığı için düz koyu demir, `Shop_Accent_Equipment` ekipman hizmet mavisi `#3F6FB5`), `Prefabs/` örnek `HomeFacade_Sample` ve `ShopFront_Sample` (sahneye yerleştirilmedi). Model ve dokular Git LFS'tedir. Yerel dönüşümler: materyal eşlemesi, normal harita türü, örnek montaj; model geometrisi değiştirilmedi. Kit, tezgâh/raf/tabela içermez: `ShopFront_Sample` tezgâhı ve tabelayı yerel ilkel bloklarla kurar. Ayrıntı ve ölçüm: [P4-7-KIT-PREP.md](../reports/P4-7-KIT-PREP.md) §5c–§5f. Kaynağı yeniden üretmek için `Assets/Editor/P47MegaKitSetup.cs` (`DeepDive/P4.7/Rebuild MegaKit`).

## Yerel üretim — tamir alanı seti — 26 Ekim 2026

`Assets/DeepDive/Art/Resources/RepairSet/` (kırık sandal gövdesi, üç R01 onarım parçası, malzeme tezgâhı) projeye özgü kodla üretildi: `Assets/Editor/P48RepairSetBuilder.cs`. Dış model, doku veya ses indirilmedi/yeniden paketlenmedi; lisans yükümlülüğü yok. Parçalar `Art/RepairTools/OakRepairPatch` (25 Ekim, yerel üretim) üzerine kuruludur. Kaldırma/yerleştirme/bırakma sesleri (`Art/RepairTools/OakPlank*.wav`) `Assets/Editor/P48RepairAudioBuilder.cs` ile sentezlendi; kayıt, örnek veya indirme yoktur. Ayrıntı: [P48-REPAIR-SET-20261026.md](../reports/P48-REPAIR-SET-20261026.md).

## P4.11 / #218 — doğrulanmış balık kaynaklarını getirme komutu (2 Kasım 2026)

- **Model lisansı:** [Quaternius Animated Cute Fish Pack](https://quaternius.com/packs/cutefish.html), Şubat 2020, **CC0**. Orijinal rig+klipler; iki seçili dosya `Humphead.fbx` (levrek çalışma silueti) ve `Anglerfish.fbx` (fener balığı). Quaternius'a teşekkürler.
- **Güvenli kaynak kopyası:** Herkese açık [algosup proje deposu, sabit commit](https://github.com/algosup/2024-2025-project-2-serious-game-team-1/tree/25c512ed6c7c70b904671ba2be76353f26c332ab/src/assets/designs/Fishs/FBX). Bu bağımsız bir topluluk aynasıdır, Quaternius'un kendi yayın deposu değildir.
- `tools/Fetch-P411FishAssets.ps1` dosyayı yalnız **sabit commit** üzerinden getirir, gerçek Git **blob SHA-1** ve bayt uzunluğunu kontrol eder; mevcut farklı dosyaları asla ezmez, ayrı kararlı Unity `.meta` GUID'lerini üretir.
- **İçe alındı:** `Humphead.fbx` ve `Anglerfish.fbx` (ayrı kararlı `.meta` dosyalarıyla **Git LFS**), `SeaBass.prefab`, `Grouper.prefab`, `Lanternfish.prefab`, bunların URP materyalleri ve `DiveTestArea.unity` sahnesindeki **15 mevcut NGO balığın beş tür × üç birey** olacak şekilde düzenlenmiş sürümü, PR #238'de. Otomatik Unity 6000.3.23f1 sahne oluşturma ve Linux player build'i başarılı çalıştı. Bu teknik teslim **oyun/Windows/görsel kabulünün tamamlandığı anlamına gelmez**.
- `.github/workflows/p411-cc0-fish-source.yml` artık **yalnız okuma** izniyle mevcut FBX baytlarını/Unity metalarını doğrular ve 7 günlük kontrol artifact'i üretir. Sınırlı ilk üretimden sonra GitHub Actions'ın sahneyi/assetleri otomatik commit etme yetkisi kaldırıldı.
- Unity Editor 6000.3.23f1 kurulu çalışma kopyasında `pwsh tools/Fetch-P411FishAssets.ps1 -AuthorScene -UnityEditor '<Unity.exe>'` önce iki FBX'i getirir, sonra `P411FiveSpeciesSceneSetup.Apply` ile 15 mevcut NGO balığını beş gerçek tür modeline yeniden yazar; sahne/prefab/meta değişikliklerinin tekrar repo kaydı ve runtime testi zorunludur.
- Binary kaynak ve sahne üretimi teknik olarak kaydedildi; **yeni beş türün gerçek av/ölüm/çantaya alma/satış/çekim/ansiklopedi zinciri, kamera yakın/uzak okunurluğu, 1/2/4 süreç ve son Windows/human görsel kabulü** ayrı koşullarda incelenmeden #218/#164 kapanmaz.

## Kullanıcının sağladığı Quaternius FBX paketleri — 18 Ekim 2026

- `FBX-20261017T212443Z-1-001.zip`: [Ultimate Buildings](https://quaternius.com/packs/ultimatetexturedbuildings.html), bina FBX/materyal sürümü.
- `FBX-20261017T212451Z-1-001.zip`: [Animated Cute Fish](https://quaternius.com/packs/cutefish.html), balıklar/ahşap sandal/iskele.
- `FBX-20261017T212537Z-1-001.zip`: [Ultimate House Interior](https://quaternius.com/packs/ultimatehomeinterior.html), ev eşyaları. İçindeki tekrar balık ZIP'i kullanılmadı.

Üç resmî Quaternius paket sayfasındaki **CC0** kaydı 18 Ekim 2026'da okundu. Kaynak FBX'ler `Assets/DeepDive/Art/Supplied/`, yerel URP materyalleri ve metreye uyarlanmış prefablar `Assets/DeepDive/Art/Resources/SuppliedKit/` içindedir; model dosyaları Git LFS'tedir. Arşivlerde harici atlas dokuları yoktur; FBX materyal renkleri URP'ye taşındı, eksik atlas varmış gibi davranılmadı. 18 Ekim tarihli üç tür sürümünde Levrek için CoralGrouper modeli geçici vekildi; 2 Kasım #238 yazarlık paketinde levrek çalışma silueti Humphead, orfoz CoralGrouper, fener balığı Anglerfish olarak ayrıldı. Tuna ve RedSnapper kendi kimlikleriyle korunur. Atıf zorunlu olmamakla birlikte Quaternius'a teşekkürler.

## Kullanıcının Quaternius Pirate Kit paketi (kıyı seti) — 30 Ekim 2026

Kaynak: kullanıcının depo dışında sağladığı `Pirate Kit - Nov 2023-20261016T191140Z-1-001.zip` (dosya adındaki damga 16 Ekim 2026; 18 Ekim 2026 kararıyla kıyı parçaları için seçildi), [resmî paket sayfası](https://quaternius.com/packs/piratekit.html). Sayfada 30 Ekim 2026'da okundu: **CC0**, 71 model, FBX/OBJ/Blend/glTF, ücretsiz. ZIP'in içinde lisans dosyası yoktur; CC0 kaydı yalnız resmî sayfaya dayanır. Atıf zorunlu değil; Quaternius'a teşekkürler.

Depoya yalnız 16 kıyı parçası ve atlas dokusu alındı: `Assets/DeepDive/Art/Supplied/PirateKit/` (`Models/` 16 FBX, `Textures/Atlas_Pirate.png`; model ve doku Git LFS'te). URP atlas malzemesi, importer eşlemesi ve metre ölçekli prefablar (`Assets/DeepDive/Art/Resources/ShoreKit/`) kodla üretilir: `Assets/Editor/P47ShoreKitSetup.cs`. Karakter, silah, gemi, ev ve diğer 55 model alınmadı. Stil notu: Pirate Kit düz renk atlaslıdır, ev cephesi için seçilen MegaKit dokuludur; yan yana uyum #211 birleşince ayrıca değerlendirilir. Ayrıntı: [P47-SHORE-KIT-20261030.md](../reports/P47-SHORE-KIT-20261030.md).

## Kullanıcının Tripo motorbotu — 18 Ekim 2026

Kaynak arşiv: `luxury+motorboat+3d+model.zip`; FBX kimliği `tripo_convert_7888c55b-2cb4-455c-804a-c9ae75a50e4e`. Kullanıcı bu sohbette **"Biz ürettik, GitHub'a da koyabilirsin"** diyerek kendi üretimi olduğunu ve kaynak paylaşım iznini bildirdi. Üretim tarihi/hesap planı arşivde bulunmuyor; bunlar uydurulmaz. [Tripo şartları](https://www.tripo3d.ai/terms) §5.2 ve [resmî kullanım açıklaması](https://www.tripo3d.ai/help/privacy-policy/how-to-use-tripo-models-commercially) 18 Ekim'de okundu; haklar hesap planına bağlıdır. Bu kayıt CC0 veya bağımsız bir üçüncü kişi lisans doğrulaması iddiası değildir; ticari yayın bu görev kapsamında değildir.

`Assets/DeepDive/Network/Resources/BoatArt/TripoMotorboat/` içinde kaynak FBX, beş özgün doku, Unity `.meta` dosyaları, yerel URP materyali ve ölçek/pivotu düzenlenmiş görsel prefab tutulur. Model/dokular Git LFS ile taşınır. Kullanım: satın alınan `boat-2` motorbotunun görseli; dört koltuk/host hareketi/rota otoritesi yeniden yazılmaz. Başlangıç sandalı veya fiziksel tamir animasyonu değildir. Yeni Tripo çağrısı, kredi harcaması veya satın alma yapılmadı.

## Ortak build karakteri — 23 Eylül 2026

`CoastalDiver` ve `CoastalArms`, Quaternius **Ultimate Modular Characters / Humanoid Rig / Beach** modelinden üretildi. Kaynak: [resmî paket sayfası](https://quaternius.com/packs/ultimatemodularcharacters.html), buradan bağlı [resmî dosya klasörü](https://drive.google.com/drive/folders/1USAAquX2JJWuA2m6zol0KUkFe3UkZ8zX). Lisans **CC0 1.0**, atıf zorunlu değil; Quaternius'a teşekkürler. İndirme: 22 Eylül 2026.

- `Source/CoastalHuman.fbx`: paketteki `Beach.fbx`, yeniden adlandırıldı.
- `Source/CoastalAnimations.fbx`: paketteki `Animations.fbx`; Humanoid idle/walk klipleri kullanılır.
- `Source/LICENSE-Quaternius.txt`: kaynak paket lisansı.
- Yerel dönüşümler: URP materyalleri, kola ayrılmış mesh, ekipman soketi, hava tüpü ve kodla yüzme/tutuş pozu. Gerçek yüzme animasyon klibi değildir.

Dosyalar `Assets/DeepDive/Player/Character/` altında kaynaklarıyla depodadır. Yeni checkout'ta özel hesap veya harici indirme gerekmez. Aşağıdaki Mixamo seti tarihsel/isteğe bağlıdır; ortak build kataloğunu değiştirmez.

## Önceki kaynaklar

[ASSET_PLAN.md](../plan/ASSET_PLAN.md)'deki kontrol listesine göre; her dış varlık eklenmeden önce burada kaydedilir. CC0/Mixkit gibi atıf gerektirmeyen lisanslarda bile kaynak/lisans/tarih kaydı tutulur.

| Dosya | Kaynak | Lisans | Atıf gerekli mi | İndirme tarihi | Not |
|---|---|---|---|---|---|
| `Assets/Audio/SFX/LowOxygenHeartbeat.wav` | [Mixkit — "Inside a beating heart"](https://mixkit.co/free-sound-effects/breathing/) (item id 496) | Mixkit Sound Effects Free License | Hayır | 2026-09-10 | Düşük oksijen uyarı sesi; `NetworkPlayer.lowOxygenClip` alanına Mehmet tarafından bağlanacak (issue #22, PR #28). Ham dosyanın tek başına/stok olarak yeniden dağıtımı lisansla yasak; yalnızca oyun build'i içinde kullanılır. |
| `Assets/Audio/SFX/HarpoonShot.wav` | [Mixkit — "Arrow shot through air"](https://mixkit.co/free-sound-effects/arrow/) (item id 2771) | Mixkit Sound Effects Free License | Hayır | 2026-09-10 | Opsiyonel `harpoonShotClip` adayı (issue #22, PR #28). |
| `Assets/Audio/SFX/PickupConfirm.wav` | [Mixkit — "Winning a coin, video game"](https://mixkit.co/free-sound-effects/coin/) (item id 2069) | Mixkit Sound Effects Free License | Hayır | 2026-09-10 | Opsiyonel `pickupConfirmClip` adayı (issue #22, PR #28). |
| `Assets/Audio/SFX/HitConfirmSplash.wav` | [Mixkit — "Sea water splash"](https://mixkit.co/free-sound-effects/splash/) (item id 1198) | Mixkit Sound Effects Free License | Hayır | 2026-09-10 | Opsiyonel `hitConfirmClip` adayı (issue #22, PR #28). |
| `Assets/DeepDive/Player/Character/DiverBase.fbx` *(repoda yok, bkz. not)* | [Adobe Mixamo](https://www.mixamo.com/) — "Y Bot" (nötr manken) + "Swimming" (Swimming Underwater) animasyon klibi | Mixamo standart lisansı: karakter ve animasyonlar kişisel/ticari/kâr amacı gütmeyen projelerde (video oyunu dahil) telifsiz kullanılabilir; ham dosyanın tek başına dağıtımı yasak | Hayır | 2026-09-15 (ilk indirme); 2026-09-16'da PR #56 yeniden doğrulaması sırasında "Y Bot" olarak teyit edildi | Issue #54 (P3.1-C). İnsan rig'i + sualtı yüzme klibi. Public repoda ham FBX tek başına dağıtım sayılacağından `.gitignore`'da; her geliştirici kendi Mixamo hesabıyla indirir — bkz. [MIXAMO_FETCH.md](MIXAMO_FETCH.md). |
| `Assets/DeepDive/Player/Character/Animations/Walk.fbx` *(repoda yok, bkz. not)* | Adobe Mixamo — "Walking" (yalnız animasyon, `DiverBase` avatarına retarget) | Mixamo standart lisansı; ham dosyanın tek başına dağıtımı yasak | Hayır | 2026-09-15 | Issue #54; kara yürüme klibi. `.gitignore`'da, bkz. [MIXAMO_FETCH.md](MIXAMO_FETCH.md). |
| `Assets/DeepDive/Player/Character/Animations/SwimSurface.fbx` *(repoda yok, bkz. not)* | Adobe Mixamo — "Swimming To Edge" (Swimming Breastroke To Edge Of Pool) | Mixamo standart lisansı; ham dosyanın tek başına dağıtımı yasak | Hayır | 2026-09-15 | Issue #54; su üstü yüzme klibi. `.gitignore`'da, bkz. [MIXAMO_FETCH.md](MIXAMO_FETCH.md). |
| `Assets/DeepDive/Player/Character/Animations/SwimIdle.fbx` *(repoda yok, bkz. not)* | Adobe Mixamo — "Treading Water" | Mixamo standart lisansı; ham dosyanın tek başına dağıtımı yasak | Hayır | 2026-09-15 | Issue #54; su içinde bekleme/idle klibi. `.gitignore`'da, bkz. [MIXAMO_FETCH.md](MIXAMO_FETCH.md). |
| `Assets/DeepDive/Player/Character/Animations/Idle.fbx` *(repoda yok, bkz. not)* | Adobe Mixamo — "Idle" (Standing Idle) | Mixamo standart lisansı; ham dosyanın tek başına dağıtımı yasak | Hayır | 2026-09-15 | Issue #54; kara idle klibi. `.gitignore`'da, bkz. [MIXAMO_FETCH.md](MIXAMO_FETCH.md). |
| `Assets/DeepDive/Player/Character/Equipment/CameraProp.prefab`, `HarpoonProp.prefab` | Yerel üretim — Unity ilkel geometrisi (küp/silindir/kapsül) | Yok (kod ile üretildi, dış kaynak değil) | Yok | 2026-09-15 | Issue #54; kapsamlı sanat P3.1 şartı değil, yalnızca el/kol bağlantı noktasını netleştiren yer tutucu. Gerçek model sonraki bir sanat geçişinde değiştirilebilir. |

## Ekipman mağazası prefabı (#249) — 7 Kasım 2026

`Assets/DeepDive/Art/Resources/CityKit/EquipmentStore.prefab` yeni bir dış kaynak içermez. Duvar, zemin, çatı, pencere ve sandık modülleri ile `MI_*` malzemeleri depodaki Quaternius Medieval Village MegaKit'ten (yukarıdaki MegaKit bölümünde kayıtlı, CC0 1.0); raflar, tezgâh, masa, kasa, tabela, ışık gövdeleri ve sekiz ekipman ürününün yer tutucu modelleri Unity ilkel geometrisinden `Assets/Editor/P410EquipmentStoreBuilder.cs` ile üretilir (dış kaynak, indirme veya lisans yok). Yeni materyaller `CityKit/Materials/Store_*.mat` altındadır. Yeniden üretmek için: **DeepDive / P4.10 / Build equipment store prefab**.

## Köy ve ortak ev görselleri (#171) — 6 Aralık 2026

Cephe, çatı ve ahşap için depodaki Quaternius Medieval Village MegaKit (CC0 1.0) kullanılır. Perde, yatak tekstili, seramik, sarkıt lamba ve tente ağları Unity'de bu proje için üretildi. Art paketini **DeepDive / P4.10 / Build village and shared home** komutu hazırlar.

[CoastalKilim.png](../../Assets/DeepDive/Art/Resources/CityKit/Textures/CoastalKilim.png) proje için yerleşik OpenAI ImageGen ile özgün olarak üretildi.

> Use case: stylized-concept. Asset type: base-color texture for a single large rectangular handwoven rug in a stylized believable Mediterranean fishing village in Unity. Generate an original, horizontal 3:2 interior rug albedo. True straight top-down orthographic, flat and edge-to-edge like a UV texture, perfectly axis-aligned, every edge flush to its canvas edge. Rug has a balanced Aegean kilim-inspired geometric border and medallion with small repeated woven diamonds and faded bands, textured woven yarn and a touch of wear, dyed terracotta, deep muted petrol teal, sand, tobacco and warm ivory. Cohesive restrained palette and clear broad graphic forms at game distance. Diffuse flat lighting, evenly exposed, no shadow, no wrinkles or perspective, no fringe beyond image, no visible ground, no text, no symbols resembling characters, no label or watermark. It should fill every pixel in a precise rectangular texture usable directly as an albedo.

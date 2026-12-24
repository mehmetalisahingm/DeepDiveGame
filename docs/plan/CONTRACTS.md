# Ortak sistem sözleşmeleri

## 2 Aralık 2026 — serbest tekne, çapa ve kafa kamerası ürün sınırları

- #360/#361: Ön sürücü koltuğundaki bağlı oyuncunun kontrol girdisini host doğrular. Hareket, çapa ve dört koltuk aynı aktif tekneye bağlıdır. Tekne güvenli suda durunca seçilen konumda çapa açılır ve güverteden dalış/yeniden binme kullanılır. Su ekibi dışarıdayken seyir bekler. Çapa kaldırıldıktan sonra limana elle dönülür. Sürücü kopunca kontrol durur. Liman ve dalış işaretlerinin harita işlevi korunur.
- #360: Normal açılışta host elle sürüşü kurar ve otomatik sefer isteklerini reddeder. Yalnız geliştirme derlemesinde `-p3-fixed-route-regression` eski rota testlerini açar. Limanda binme erişimi kuru iskeledeki inme noktasından ölçülür. Seyirde ve rıhtımda harita teknenin host konumunu gösterir. Ağ eşleşmesi `DeepDive-P4-11-Helm1` kullanır.
- #362: Kafa kamerası satın alınabilen ve tahsis edilen ayrı takılı ekipmandır. Eller zıpkın kullanmaya devam eder. Host gerçek klip başlangıcında ve devamında sahipliği, takılı cihazı ve mevcut süre/kotayı doğrular. Elde kamerada eski tutuş koşulu sürer. Gerçek klip, PC oynatma ve tek yayın hakkı kullanılır.
- #363: Ürün kampanyasında başlangıç koşulu dört gerçek oyuncudur. Geçici kopma ve aynı kayıt sahibine dönüş ayrı akıştır. 1/2 süreçli geliştirme regresyonları devam eder. Eski kayıtlar ve #207/#164 kabul sınırları korunur.

Aşağıdaki eski sabit rota ve solo ürün maddeleri önceki teslimin sözleşmesidir. Yeni ağ/seri kayıt ayrıntıları ilgili PR'ların sahibi ve tüketicileriyle doğrulanır.

5 Kasım #257 ortak av çalışma sözleşmesi: Hostun doğruladığı başarılı av toplama sırasında, sahneden kaldırılacak aynı network nesnesine açık çekimler mevcut değerlendirme ve gerçek klip yolundan bitirilir; başka hedefin kaydı etkilenmez. Çekimin geçerli süre/kalite ve güvenli dönüş koşulları değişmez. İstemciye sunucu kaynaklı durdurma bildirimi eklenmesi nedeniyle protokol `DeepDive-P4-8`'dir; tüm oyuncular aynı build'i kullanmalıdır. Gerçek klip kareleri 640×360 JPEG, saniyede 5 kare ve mevcut kamera süre sınırlarıyla üretilir. Toplam depolama kotası ve av ağırlığının içerik ödülüne bağlanması ayrı işlerdir; bu değişiklik nihai görsel veya çok oyunculu kabul değildir.

Klip karesi hostta alınırken yalnız kaydı yapan oyuncunun kendi render bileşenleri geçici gizlenir; çekimden sonra önceki durumları geri yüklenir. Diğer oyuncular, normal oyun kamerası, otorite ve çarpışma değişmez. Yakın ve okunur av kadrajı ayrıca doğrulanmalıdır.

4 Kasım #253 kamera çalışma sınırı: host kayıt açılışındaki kademeyi kilitler; temel/ileri/pro süreleri 15/30/45 saniyedir. Süre bitişinde normal kayıt değerlendirme/gerçek klip yolu bir kez çalışır; HUD süreyi gösterir. Sunucu kaynaklı otomatik durdurma bildirimini eski istemciler anlamadığından protokol DeepDive-P4-7; eski sürüm aynı odaya bağlanmaz. Sayılar oyun dengesi için çalışma değerleridir. 10M kanal hedefi, gerçek balık boyutu ile ödül ve depolama politikası #252/#254/#255 altında henüz uygulanmış sayılmaz. Kanıt ve sınırlar [kamera raporu](../reports/P253-CAMERA-LIMIT-20261104.md).

3 Kasım P4.10/#246: ShopCarryView yalnız mevcut host-written SelectedShopItem aynasını sunar; yeni RPC/protokol/save veya stok otoritesi yoktur. Seçilen ürün, mevcut özgün ahşap kasanın sığ sepet varyantında gösterilir; iki rig aynı gerçek grip markerlarını izler. Ret seçimi korur; boş/iptal/ödenmiş/aşama nedeniyle temizlenmiş ayna eski sepeti gizler. Native pasif/yüzüş/oturma/tamir/kayıt ve başka aktif eylem sunumu önceliklidir. Geç katılan kişi mevcut aynayı doğrudan tutma pozunda görür; eski pickup animasyonu oynatılmaz. Oyuncu kökü, kamera yönü/FOV, hareket ve ekonomik işlem animasyona bağlanmaz. Tam iç mimari/şehir ve son insan kabulü #162/#164'te kalır.

3 Kasım P4.10/#241: ShopShelfAnchor mevcut ekipman/onarım kataloğundaki teşhir örneğidir, tekil envanter veya stok değildir. F hedefi host mesafe/görüş/aşama ile doğrular ve NetworkPlayer.SelectedShopItem aynasını yazar; seçimde ödeme/edinim yoktur. Kasada mevcut TownServiceHandler/EconomyManager işlemi tamamlanır; yalnız kabul edilen aynı ürün seçimi temizler, ret seçimi korur. İptal/5 m dışına çıkış/dalış/pasiflik/oturma/tamir/gün kapanışı ve yeni spawn geçici seçimi siler. Yeni NetworkVariable ve owner-only iptal RPC düzeni nedeniyle protokol DeepDive-P4-6; eski build bağlanamaz. Save şeması değişmez. Normal fiziksel panel raf/kasa yolunu kullanır; mevcut doğrudan satın alma API yetki ve QA geriye uyumu korunur. Tam şehir, elde ürün taşıma ve son görsel kabul bu ilk bağlantı değildir.

26 Ekim Q07/Q08 su görsel sözleşmesi: `OceanPresentation`, `SwimVolume` collider üst yüzeyini sabit optik temel alır; shader dalgaları NGO `ServerTime` ve mevcut gün/hava aynasıyla sürülür. Dalgalar kozmetiktir; oyuncu/koltuk/rota/oksijen/hasar otoritesi taşımaz. URP depth/opaque texture ve `OceanUnderwaterFeature` aynı oyun/klip kamerasına gerçek kırılma, soğurma ve ışık uygular. Yüzeye yaklaşan mevcut kapsül için `SurfaceCameraRules` en çok 0,35 m sürekli görsel göz/beden kaldırması verir; kök/collider oynamaz, host eylem ve kayıt ışınları aynı `RecordingEyePosition` kullanır. Yeni RPC, save şeması veya protokol yoktur. Kullanıcının tek kişi uygulama ataması #163'te kayıtlıdır; #164 nihai kabulü açıktır.

26 Ekim P4.9 / 9-2 uygulaması: `EquipmentVisualTransition` host `HeldEquipment`/`CameraTier` aynasından yalnız geçici görünür mod ve indirme oranı üretir; gameplay `CurrentHeldEquipment` kullanır. `PlayerPresentationView.DisplayedEquipment` otorite değildir. Normal değişim 0,14 s indir + 0,14 s kaldır; hızlı geri seçim mevcut ara pozdan döner. Kayıt, tamir ve pasif/oturur durum önceliği ara pozu temizler. Kamera/oyuncu kökü/input/ödeme/kayıt işlemi görsel geçişle geciktirilmez; yeni RPC/protokol/save alanı yoktur. [Teknik ve gerçek kamera kanıtı](../reports/P49-EQUIPMENT-TRANSITIONS-20261026.md); #161'in sonraki eylemleri ve #164 nihai kabulü ayrıca açıktır.

25 Ekim 2026 sıra kararı: P4.6/P4.7 eski ara-kabul kayıtları ertelenerek idari kapatılır; P4.7–P4.11 üretimi gerçek kod/varlık girdileriyle ilerler. Ortak/ayrı PC/çok gün/son görsel kontroller P4.12/#164 [erteleme defterindedir](DEFERRED_ACCEPTANCE.md). Aşağıdaki eski kapı/yalnız #187 istisnası metinlerinin önünde bu açık kullanıcı kararı geçerlidir. API, save, D06 ve otorite kuralları değişmez; #207 kusuru açık kalır. P5/P6 nihai kabulü bekler.

23 Ekim kamera sunumu: yerel REC ve geçen süre yalnız `RecordingNetworkBridge` host cevabındaki aktif kayıt durumundan türetilir; gönderilmiş/ret edilmiş Start isteği REC açmaz, ret edilen Stop aktif kaydı ve süresini sıfırlamaz. Kabul edilmiş Stop/oturum kapanışı/dalıştan çıkış süreyi temizler. Vizör owner ekranındadır; scene render ile arşivlenen gerçek klibe HUD eklenmez. Hedefin network ID'si kullanıcıya gösterilmez; kayıt puanı/fiyatı veya sahte pil/çözünürlük değeri sunumla üretilmez. Bu dar kullanıcı talebi faz/nihai sanat kabulü değildir.

21 Ekim güncel uygulama kararı: P0–P3 kapalı, P4 açık; P5/P6 kilitlidir. R01/R02/R11 alan onayları ve Mehmet'in 19 Ekim kararı [#186 sözleşme kaydında](P48_REPAIR_CONTRACT_PROPOSAL.md) kaynak yorumlarına bağlıdır. Üç ahşap/bağlantı grubu, eski üç ID, v9 acquired/completed ayrımı ve S1 kuru kızak kullanılır. `repair-drop-0` ortak malzeme askılarının gerçek tüketicisidir. Geçerli request kimliğinin terminal reddi hedef/kaynakla birlikte saklanır; yalnız SaveFailed aynı payload ile yeniden denenebilir. Aşağıdaki eski tarihli taslaklar tarihsel bağlamdır; #141/#159 ve sanat/oyuncu kabulü ayrıca açık kalır.

Plan 3.0 — 15 Eylül 2026. P3 açık, P4–P6 kilitli. İnsan/ekipman, NPC/çanta/sandal sözleşmelerine harita, ayrı kamera satın alma, ev/gün/uyku, medya/kanal, tekne sahipliği ve boss bağlantıları eklendi. Yeni bölümler **tasarımdır; uygulanmış API veya ekip uzlaşısı değildir**. İlgili ara teslimden önce etkilenen alan sahipleri netleştirir; davranış kaynağı [WORLD_SYSTEMS](WORLD_SYSTEMS.md)'tir.

Durum: ihtiyaç duyulan fazdan önce birlikte kesinleştirilecek tasarım. Buradaki tip isimleri uygulanmış sınıflar veya mevcut dosyalar değildir. Görev kodları: A=Mehmet, B=Utku, C=Mert.

Amaç: Mehmet, Utku ve Mert'in birbirine bağlanabilen sistemler üretmesi. P0'da yalnızca P1 için gereken kimlik/oturum bağlantıları kesinleşir. Av/çanta ayrıntıları P2 öncesinde, çekim/ekonomi/kayıt ayrıntıları P3 öncesinde netleşir. İleriki fazın taslağı o özelliği erken uygulama izni vermez.

19 Ekim [dünya kalite planının](WORLD_QUALITY_DELIVERIES.md) uygulama öncesi seam'leri: geometri taşınırken stable hizmet/PC/yatak/rota/berth/save kimlikleri korunur; su shader/dekor animasyonu host hareket/av/ödeme otoritesi değildir; tür/habitat/fiyat tek ortak katalog eşlemesinden tüketilir. Q11'de fiyat ve varsa ağırlık semantiği, Q10'da canlı/collider/erişilebilir av, Q12'de keşif/arena ve tek kalıcı ödül alanlarca kesinleştirilir. Görsel örnek bu sözleşmeleri veya eski kampanyayı sessizce değiştirmez; bu not henüz uygulanmış API değildir.

Tarihli uygulama notları kendi gününün kanıtıdır. 14 Eylül ayrı çalışma dalının durumu [P3-WIP-HANDOFF](../reports/P3-WIP-HANDOFF.md)'ta; yeni kapsamın kabul koşulları [PHASES](PHASES.md) ve [GAMEPLAY_LOOP](GAMEPLAY_LOOP.md)'tadır. Özellikle mevcut dalış sonu ödeme hattı, P3.2'de NPC'ye teslim akışına dönüştürülecektir.

P1 uygulamaları ortak akışa bağlandı: [entegrasyon kaydı](../reports/P1-INTEGRATION-REPORT.md),
[çalıştırma](../P1_PLAY.md). `Core.Contracts.PlayerId.Value` oturumluk ulong bağlantı
kimliğidir; host için 0 geçerlidir. Mert'in geçici string kimliği kullanılmaz.
`SessionState` ve hazır bilgisi Mert'in `DeepDive.Session` modülündedir.
`ISessionNetworkBridge.RequestSceneLoad` kabul/red döndürür; reddedilen yükleme
aşama/revision değiştirmez. `Composition.SessionNetworkAdapter` gerçek ağ listesini,
hazır isteklerini ve sahne yüklemesini bağlar. İstemci kimliği ağ bağlantısından
alınır; aşama değişimini sadece host yapar. Yeni katılım yalnız Lobby'de ve sahne
yüklenmiyorken kabul edilir. UI `ISessionControls` kullanır; test oyuncusu üretmez.
Bu uygulama kaydı, diğer kişilerin incelemesi veya faz kabulü yerine geçmez.

## Sistem sahipliği

Bu tablo uygulama sahipliğidir. Kullanıcı atamasıyla görsel/ses üretimi, kaynak seçimi ve tutarlılık Mert'te; ortak tasarımda son karar ve birincil insan netcode incelemesi Mehmet'tedir. [Ortak sorumluluk kaydı](P0_MEETING.md) sınırları açıklar. Mert görsel/ses kaynaklarını sağlar; alan sahibi kendi koduna/sahnesine bağlar. Ağ inceleyicisi atanması, alan sahiplerinin kendi co-op uygulama ve test sorumluluğunu devretmez; API değişiklikleri etkilenen kişilerle koordine edilir.

| Alan | Sahip | Sınır |
|---|---|---|
| Oyuncu kontrolü ve ekipman kullanımı | Mehmet | Giriş, insan animasyonu/yerel eller/uzak gövde, yürüme/yüzme, zıpkın/kamera kullanımı, oksijen/sağlık, kuşanılan ekipmanın etki ve görünümü |
| Ağ bağlantısı | Mehmet | Bağlan/ayrıl, oyuncu oluşumu, iletişim/transport, ağ sahne yükleme mekanizması |
| Oturum aşamaları | Mert | Hazırlık/dalış/dönüş/sonuç durumu, hazır oyuncular ve geçiş koşulları; gerçek yüklemeyi Mehmet'in ağ servisi yürütür |
| Canlılar ve dünya | Utku | Tür tanımları, oluşma, AI, vurulma/ölüm, av nesnesi, kumsal/su geçişi, derinlik kesimleri ve sandal rotası/demirleme yerleşimi |
| Çekim değerlendirme | Utku | Hedef görünürlüğü, mesafe, kayıt süresi, kalite ve dalış içi tekrar kuralı |
| Çanta/depo ve ekipman sahipliği | Mert | Tekil eşya örnekleri, kapasite doğrulaması, depoya aktarım, ekipman satın alma ve tahsis |
| Ekonomi ve ilerleme | Mert | Fiziksel NPC hizmetleri, satış fiyatı, çekim teslimi/ödemesi, para, geliştirmeler, onarım ve aynı bölgedeki rota açılması |
| Sandal hareketi ve yolcu bağlantısı | Mehmet | Hostun doğruladığı koltuk/binme/inme ve rota üzerinde ağ hareketi; rota içeriği Utku'dan gelir |
| Sandal ilerlemesi ve sefer koşulları | Mert | Parça/onarım/kayıt, rota açılma ve yolcu hazır kuralları; hareketi Mehmet'in servisi yürütür |
| Gün/ev/kanal ve görevler | Mert | Ortak saat/uyku/kapanış, PC arşiv/yayın/gelir, ev/tekne sahipliği ve günlük görev kaydı |
| Klip medyası | Mehmet | Kayıt cihazı bakışından görüntü/oyun sesi, medya aktarımı/bütünlüğü/oynatma; ekonomik sonuç Mert'te |
| Keşif/ansiklopedi/boss | Utku | Keşif ve tür gözlemi, boss AI/evre/sonucu ve çekim kanıtı; UI/kalıcı ilerleme Mert, oyuncu hasarı Mehmet |
| Kalıcı kayıt | Mert | Şema sürümü, tamamlanmış kontrol noktaları, bütünlük ve yedek |
| Alan arayüzleri | İlgili alan sahibi | Mehmet dalgıç HUD'ı, Utku hedef/kalite geri bildirimi verisi, Mert envanter/dükkân/oturum ekranı |
| Ortak veri ve bileşim | Mehmet/Utku/Mert incelemesi; entegratör koordinasyonu | Kimlikler, arayüzler, başlangıç bağlantıları ve ortak yapılandırma |

## Bağımlılık yönü

Önerilen mantıksal modüller: `Core.Contracts`, `Player`, `World`, `Progression`, `Session` ve `Composition`.

- Alan modülleri ortak sözleşmelere bağımlıdır; birbirlerinin iç sınıflarını veya sahne nesnelerini arayarak iş yapmaz.
- `Composition`, gerçek uygulamaları başlangıçta birbirine bağlar. Küçük ve açık bir bileşim noktası yeterlidir; özel bir framework yazılmaz.
- Static tür/eşya tanımları Unity varlıklarıyla tutulabilir. Ağda ve kayıtta sabit tanım kimliği taşınır; ScriptableObject nesnesi kalıcı oyuncu verisi gibi kullanılmaz.
- Çalışan durum, test sağlayıcısı ve kalıcı kayıt birbirinden ayrılır. Test sağlayıcıları teslim build'inin gerçek oyun yolunda aktif bırakılamaz.
- P1 için gereken modül sınırları P0'da belirlenir; sonraki bağlantılar ilgili fazdan önce netleşir. Bütün modüllerin içi P0'da yazılmaz; ortak isimler tek taraflı değiştirilmez.

## Ortak veri sözlüğü

| Veri | Asgari alanlar ve kural | Üretici → tüketici | İlk gerçek kullanım |
|---|---|---|---|
| PlayerId | Oturum oyuncu kimliği; ağ bağlantı kimliğiyle eşleştirme. Kalıcı kampanya sahibiyle karıştırılmaz | Mehmet → tümü | P1 |
| SessionState | Aşama, sessionId, isteğe bağlı diveId, regionId ve revision | Mert → Mehmet/Utku/UI | P1 |
| DiveId | Her dalış için tekil kimlik; sonraki dalışta değişir | Mert → tümü | P2 |
| SpeciesDefinition | Sabit speciesId, sınıf, davranış parametreleri, ağırlık aralığı | Utku → Mehmet/Mert | P2 |
| ItemDefinition | Sabit itemId, kategori, kapasite/fiyatla ilgili temel tanımlar | Mert; Utku tür eşlemesini inceler → tümü | P2 |
| CaptureResult | captureId, diveId, speciesId, ağırlık, varsa kalite, av nesnesi kimliği | Utku → Mert | P2 |
| InventoryState | playerId, itemInstanceId listesi, mevcut ağırlık, kapasite, revision | Mert → Mehmet/UI | P2 |
| RecordingCandidate | requestId, diveId, playerId, hostun çözdüğü IRecordingTarget bileşeni; Start/Stop ayrı metot, istemci süresi yok | Mehmet → Utku | P3 |
| RecordingResult | recordingId, diveId, playerId, tür/olay kimliği, kalite kademesi (0 ödülsüz, 1–4 Bronze/Silver/Gold/Platinum), hostun ölçtüğü geçerli süre | Utku → Mert/Mehmet | P3 |
| EquipmentDefinition | equipmentId, yuva, seviye, etkiler; para/alış fiyatının sahibi Mert | Mert → Mehmet | P3 |
| LoadoutState | playerId, takılı equipmentInstanceId değerleri ve revision | Mert → Mehmet | P3 |
| DiveSummary | Güvenli dönenler, korunan av/çekim kimlikleri, kayıplar ve kontrol noktası kimliği | Mert → Mehmet/Utku/UI | P2; parasal alanlar P3 |
| TransactionResult | requestId, kabul/red, reasonCode, etkilenen revision | İşlemin sahibi → isteği yapan/UI | P2 |
| SaveSnapshot | schemaVersion, campaignId, checkpointId, ortak para/depo/ekipman/ilerleme ve tamamlanmış ödeme kimlikleri | Mert → disk/yedek | P3 |

### Plan 3.0 ek veri taslakları

Bu adlar kavramsal sözleşmelerdir; yeni sınıfların imzaları değildir. Mevcut tiplere alan eklemek yeterliyse ikinci bir veri sistemi yazılmaz.

| Veri | Asgari alanlar / kural | Üretici → tüketici | Teslim |
|---|---|---|---|
| PlayerPresentationState | playerId, görünüm, locomotionMode, onaylı hız/yön, activeEquipmentInstanceId, kullanım/kayıt durumu, revision | Mehmet; loadout Mert → bütün istemciler | P3.1 |
| EquipmentVisualDefinition | equipmentId/seviye, yerel el/uzak gövde modeli, tutuş/bağlantı pozu, efekt kimlikleri | Mert kaynak/katalog → Mehmet; çekim yeteneği Utku | P3.1; üst kameralar P4.3 |
| ServicePointDefinition | Sabit serviceId, hizmet tipi, worldAnchor, etkileşim mesafesi, katalog | Mert → Mehmet etkileşim / ekonomi / UI | P3.2 |
| PendingTurnInState | Tekil av/kayıt kimliği, kaynak DiveId, güvenli dönüş durumu, carryingPlayerId veya ortak emanet, paid/sold durumu, revision | Mert; aday kayıt Utku/Mehmet → UI/kayıt | P3.2 |
| DiveParticipantState | DiveId, playerId, Active/Returned/Passive durumu; Returned oyuncu için ikinci dalış hakkı yaratılmaz | Mert; canlılık/konum Mehmet → tümü | P3.2 |
| BoatRepairState | boatId, gerekli/tamamlanan parça kimlikleri, Broken/InProgress/Repaired, revision | Mert → Mehmet/Utku/UI/kayıt | P3.3 |
| BoatTripState | boatId, tripId, routeId, Docked/Outbound/Anchored/Inbound, seat→player eşlemesi, sefer grubu, sefer sorumlusu, revision | Mert sefer koşulları; Mehmet hareket → tümü | P3.3 |
| DiveRouteDefinition | routeId, departure/anchor kimlikleri, rota noktaları, gerekli tekne sınıfı, kesim/derinlik/dönüş süresi | Utku; açılma Mert → Mehmet/UI | Yakın P3.3; ileri P4.3 |
| RecordingCapability | equipmentId/seviye, doğrulanmış menzil, düşük ışık yeteneği/ışık konisi | Mert katalog → Mehmet/Utku | P4.3 |
| WorldMapState | regionId, onaylı oyuncu/aktif boatId konumları, iskele; keşfedilmiş hücre/yer/işaret ve revision | Mehmet konum, Utku keşif → Mert UI/kayıt | P3.3; keşif P4.1 |
| CampaignDayState | campaignId/dayId, saat, Running/Closing/Summary/Morning, uyuyan/etkin oyuncular, hava tohumu, revision | Mert → herkes; oyuncu/su durumu Mehmet | P4.1 |
| DaySummary | dayId, satılan av, gelir/gider, keşif/kayıp, yayın kuyruğu, ilerleme, kapanış kimliği | Mert; olay üreticileri A/B → UI/kayıt | P4.1; kanal P4.2 |
| RecordingClipManifest | clipId/recordingId/dayId, kameracı, doğrulanmış konu/kalite, süre, içerik hash/boyut, medya hazır durumu, güvenli dönüş | Mehmet medya, Utku sonuç → Mert arşiv/yayın | P4.2 |
| PublicationState | publicationId/clipId, NPC veya Kanal ticari hakkı, başlık/kapak, queuedDay/resultDay, izlenme/takipçi/gelir, settledId | Mert → PC/UI/kayıt | P4.2 |
| VesselOwnershipState | ownedVesselInstanceId listesi, definitionId, activeBoatId, sandık eşya kimlikleri, revision | Mert → Mehmet hareket/Utku rota/UI | P4.3 |
| SpeciesDiscoveryState | speciesId, görülme/çekim/av/araştırma kanıtları, açılmış bilgi, ödül kimlikleri | Utku → Mert ansiklopedi/kayıt | P4.1; içerik P4.4 |
| BossEncounterState | encounterId, evre, host hedef/sağlık, araştırma/yenilgi, güvenli sonuç ve rewardId | Utku; hasar Mehmet → Mert ilerleme/kayıt | P4.4 |

## Birimler ve kimlik kuralları

- Mesafe metre, süre saniye, ağırlık gram olarak tanımlanır. UI isterse kilogram gösterir.
- Para tam sayı oyun kredisi olarak tutulur; ekonomi hesabında kayan noktalı para kullanılmaz.
- Ağ zamanı için kritik süreler ev sahibinin zamanından doğrulanır; istemcinin gönderdiği kayıt süresi doğrudan kabul edilmez.
- Statik tanım kimlikleri yeniden adlandırılınca eski kaydın davranışı planlanır; görüntülenen isim kimlik yerine kullanılmaz.
- Av/eşya/çekim örnekleri tekil kimlik taşır. Oturum içi ağ nesnesi kimliği tek başına kalıcı eşya kimliği değildir.
- Her değiştirici istek requestId taşır; ev sahibi aynı isteği ikinci kez yeni işlem olarak uygulamaz.
- Ortak para ve envanter değişimleri artan revision ile yayınlanır; eski cevap yeni durumu geri alamaz.

## Yetki ve iş akışları

Oyuncu kendi girdisini, kamerasını ve yerel görsel/ses geri bildirimini yönetir. Sonuç doğuran canlı, oksijen, eşya, para ve ilerleme değişikliklerini ev sahibi doğrular. Bu model ev sahibine güvenilen arkadaş co-op modelidir; ev sahibine karşı tam hile koruması iddiası yoktur.

### Av alma

P2 #26 uygulaması: Composition içindeki `DiveInventoryBinding`, World'ün `IDiveContext` ve `ICatchClaimSink` arayüzlerini uygular. Host/Dive durumunda bağlanır; dalış/oturum kapanınca ve bileşen devre dışı kalınca kendi bağlarını kaldırır. `SessionNetworkAdapter` aynı nesnede tek `InventoryManager` kullanır. Sonuç eşlemesi: Ok → Accepted; InventoryFull → InventoryFull; WrongPhase/PlayerInactive → InvalidState; InvalidTarget/AlreadyClaimed → InvalidTarget; bilinmeyen → Rejected. [Doğrulama ve kalanlar](../reports/P2-COMPOSITION.md).

1. Mehmet, playerId/requestId/av kimliği ile toplama isteği gönderir.
2. Ev sahibi oyuncunun canlılığını, dalışını, mesafesini ve avın alınabilirliğini denetler.
3. Utku'nun av kaydı ile Mert'in çanta kapasitesi birlikte doğrulanır.
4. Avı alınmış işaretleme ve çantaya ekleme tek mantıksal işlem olarak tamamlanır; kapasite yetersizse av yerde kalır.
5. Sonuç ve güncel envanter ilgili oyunculara gönderilir; ikinci eşzamanlı istek reddedilir.

Utku'nun av tüketme işlemi, Mert eklemeyi kabul etmeden çalıştırılamaz. Bu koordinasyonun kod konumu P2 işlerine başlamadan belirlenir; iki kişi ayrı toplama otoritesi yazmaz.

### Çekim değerlendirme

1. Mehmet değerlendirme isteğinde kamera niyetini ve hedefi bildirir; görüntü dosyası bu isteğin yerine geçmez. P3 değerlendirme hattıdır; P4.2 klip verisini ayrı medya/aktarım hattında taşır.
2. Utku ev sahibinde kayıt aralığı, görüş hattı, hedefin etkinliği, mesafe ve kadraj koşullarını denetler.
3. Kalite, doğrulanmış örneklerden hesaplanır. İstemcinin "kalite=100" veya "süre=60" beyanı ödül kaynağı değildir.
4. İlk sürüm önerisi: aynı dalışta aynı tür/olay için ekip çapında yalnızca en iyi geçerli kayıt ödüle aday kalır; farklı oyuncuların aynı hedefi kaydetmesi çoğaltma yaratmaz.
5. Oyuncu/tür-olay başına en iyi kayıt saklanır. En iyi kaydın sahibi güvenli dönemezse sonraki en iyi güvenli kayıt seçilir. Dalış/tür-olay başına yalnız tek kayıt ödüllendirilir.
6. Bir kayıt ödendiğinde yeniden değerlendirme isteği ikinci ödeme oluşturmaz.

Kalite eşikleri ve fiyat katsayıları Utku/Mert'in ortak veri tablosunda tutulur. Utku kaliteyi, Mert krediyi belirler. P3.2'de güvenli kayıt NPC'ye teslimle ödenir; P4.2'de bunun alternatifi ev PC'sindeki kanal yayınıdır. Aynı dalış/konu için en iyi güvenli kayıt tek ticari hak kazanır; NPC ve kanal aynı hakkı iki kez ödeyemez. Diğer klipler arşivde izlenebilir. P4 kamera yetenekleri görüş/kadraj/süre ve tek ödeme denetimini atlayamaz.

13 Eylül 2026 Composition bağlantısı (tarihsel uygulama; NPC teslimine dönüşüm aşağıda):
- `RecordingWorldBinding`, hostta `RecordingEvaluation.Bind(RecordingDirector)` ve oyuncu bazında `RecorderViews` adaptörlerini kurar. Misafirin bakışı hostun doğruladığı input yaw/pitch değerlerinden gelir; hostta kapalı olan misafir kamerasının dönüşü kullanılmaz.
- `DiveContext` sahibi mevcut `DiveInventoryBinding` olarak kalır. Dalış bitince kamera/evaluation bağlantıları bırakılır; yeni dalış yeni Director kullanır. Stop, Start'ta kilitlenen hedefi kullanır.
- `IsPayable` ve tekrar kayıt koruması Director içindedir; Composition Stop sırasında para ödemez. `InventoryManager.OnDiveSummaryReady` geldiğinde `Director.SettleDive(summary)` ödeme hattına iletilir.
- **Ödeme backend'i henüz eksik:** mevcut `EconomyManager.PriceFor` yalnız av fiyatıdır; çekim fiyatı/ödeme API'si değildir. Mert'in gerçek, tekrar ödemeyen kayıt API'si hazır olunca `RecordingWorldBinding.SetPaymentHandler(Func<RecordingResult, PlayerActionResult>)` ile bağlanır. Yalnız gerçek kredi işlemi `Accepted` döndürür. Sayısal fiyatlar Mert'in sorumluluğundadır.
- Ödeme handler'ı yokken `RecordingClaim` bilinçli olarak unbound kalır; sonuçlar sıfır krediyle ödenmiş sayılmaz. Dalış özetiyle bekletilen kayıtlar aynı oturumda handler sonradan bağlanınca işlenebilir, aktif sonraki dalışa karışmaz. Oturum kapanınca temizlenir; kalıcı kayıt henüz bu bağlantının kapsamında değildir.

### Satın alma ve ekipman etkisi

1. Mert ev sahibinde fiyatı, bakiyeyi, satın alma iznini, mevcut ekipmanı ve requestId'yi doğrular.
2. Para düşme ve ekipman oluşturma tek işlemdir; biri olup diğeri kaybolamaz.
3. Kampanya kontrol noktası güncellenir; ardından sonuç istemciye başarı olarak bildirilir.
4. Ekipman örneği aynı anda birden fazla dalgıca tahsis edilemez; tahsisi Mert doğrular.
5. Mehmet yeni LoadoutState üzerinden özellikleri temel değerlerden yeniden hesaplar. Aynı bildirimin tekrarı bonusu tekrar eklemez.
6. İlk sürümde satın alma/tahsis kasabada yapılır; dalış sırasında ekipman yükseltme yoktur.

Plan 3.0: yeni kampanya ücretsiz kıyı av setiyle başlar; kamera ayrı satın alınır. Kamera fiziksel bir ekipman örneğidir, dört oyuncuya tek örnek eşzamanlı tahsis edilemez. Eski kayıttaki meşru kamera/ekipman geri alınmaz; yalnız yeni kampanya başlangıcı bu kurala uyar.

### Dalış sonu ve kalıcı kayıt

- D06: kampanya kayıt sahibi host'un bilgisayarındadır. O host yokken diğerleri aynı kampanyayı sürdüremez; başka host'un açtığı ayrı kampanya öncekinin ilerlemesini otomatik almaz. Manuel kayıt aktarımı, bulut senkronu ve host devri v1 kapsamında değildir.
- Güvenli dönüşte uygun geçici av/çekimler kampanyanın bekleyen satış/değerlendirme verisine aday olur. Erken dönen oyuncunun verisi kilitlenir; bütün katılımcılar Returned/Passive olunca tek tamamlanmış dalış kontrol noktası yazılır. Kıyıya veya sandala çıkmak otomatik ödeme değildir.
- Satış/satın alma/görev ödülü aynı kalıcı işlem güncellemesinde işlenir; yeniden açılışta yinelenen para üretmez.
- Kayıt geçici dosyaya yazılır, doğrulanır ve güvenli şekilde önceki kaydın yerini alır; son sağlam yedek korunur.
- Disk hatası başarı gibi gösterilmez. İşlem geri alınır veya yeniden denenebilir hatada bırakılır; kural P3 işlerine başlamadan seçilir.
- Ev sahibi dalış sırasında giderse tamamlanmamış dalış geri yüklenmez; son tamamlanmış kontrol noktası kullanılır.
- Bir sonraki dalışta eski diveId'ye ait sayaç, av, olay veya işlem isteği yeniden kullanılamaz.

### İnsan ve elde ekipman sunumu — P3 taslak

Üretim Mert, hareket/ekipman entegrasyonu Mehmet, su geçişi Utku ile koordine edilir.

1. Hareket ve oyun sonucu mevcut host otoritesinde kalır. Görsel insan modeli onaylı hız/yön ile animasyon yapar; animasyonun kök hareketi ağ oyuncusunu ikinci kez hareket ettirmez.
2. Yerel kamera yalnız sahibince kontrol edilir; yerel el/kol ve uzak tam vücut görünürlüğü ayrıdır. Diğer oyuncu kendi kamerasını veya birinci şahıs kollarını kontrol edemez.
3. `LocomotionMode` en az kara, su üstü, sualtı, oturmuş ve pasif hâllerini ayırır. Etkin kamera/zıpkın modu tutuşla birlikte yayınlanır; her kemiği her kare ağdan göndermek şart değildir.
4. Mert'in onaylı loadout'u equipmentId/seviyeyi belirler; Mehmet aynı veriden etki ve görünümü seçer. Satın almadan bir üst kamera/tüp görünümü veya etkisi elde edilemez. Gecikmiş revision eski modeli geri getiremez.
5. Kuşanma/kullanma/saklama isteği oyuncu sahipliği, aşama ve durumla doğrulanır; görsel kayıt lambası doğrulanmış kayıt durumunu izler. Model/prefab referansı istemciden yetki olarak kabul edilmez.
6. Yakınlık/koltuk/su durumunu oyun collider'ı belirler; görsel el veya yüzme klibi av alma/hasar/ışın denetimini değiştirmez.

Kabul: iki oyuncu birbirini karada, su üstünde, sualtında ve kamera kullanımında izler; dört oyuncuda aynı ekipman/tutuş durumu görülür. Test sahnesi görüntüsü tek başına gerçek prefab entegrasyonu kanıtı değildir.

**23 Eylül insan sunumu revizyonu:** ortak katalog artık depoda kaynakları bulunan CC0 `CoastalDiver` / `CoastalArms` / `CoastalCamera` kullanır. Özel Mixamo dosyaları ortak build bağımlılığı değildir. Humanoid idle/walk + yerel yüzme/tutuş pozu, host'un mevcut onaylı `PlayerPresentationState` verisinden sürülür. `EconomyPlayerSync.BoatPartsMask`, tamamlanan üç parçanın görünürlüğünü tüm istemcilere taşır; ekonomi ikinci bir otoriteye bölünmez. Ağ düzeni değiştiği için protokol `DeepDive-P3-6`. Ayrıntı ve kabul sınırları: [teslim kaydı](../reports/P3-HUMAN-VISUAL-REPAIR.md).

### Fiziksel NPC, av satışı ve kayıt teslimi — P3 taslak

Mert servis/ekonomi/envanter sahibi; Mehmet yaklaşma/etkileşim üreticisi; Utku/Mehmet kayıt adayı üreticileridir. P3.2 öncesi birlikte kesinleşir.

1. İstek, `requestId`, `serviceId`, işlem türü ve seçilen tekil av/kayıt/ekipman kimliklerini taşır. Oyuncu kimliği hostta bağlantıdan alınır.
2. Host doğru NPC'yi/hizmeti, gerçek oyuncu mesafesini, etkileşim erişimini, kasaba/satış aşamasını ve veri revision'ını doğrular. İstemci UI'ının açık olması izin değildir; sualtından veya yanlış dükkândan işlem yapılamaz.
3. Güvenli dönüş avı **satılmamış** tutar. Çanta dünyadaki görsel temsil, envanter tek gerçek kaynaktır. Oyuncunun taşıdığı av ve ortak emanetteki av aynı kimliği iki yerde sahiplenemez; emanet teslimi kapasiteyi doğrular.
4. Av satışı seçilen sahip olunan avları tüketme, doğru fiyatı bir kez ödeme, sold kimliğini yazma ve kalıcı kontrol noktasını güncelleme işlemidir. Kapasite/para UI'ı sadece onaylı sonuçtan sonra güncellenir.
5. Kayıtta mevcut dalış/tür-olay başına en iyi güvenli sonuç kuralı korunur. NPC yalnız bekleyen ve ticari hakkı kullanılmamış adayı kabul eder; iki oyuncu aynı adayı teslim ederse bir kez ödeme olur. P4.2'de kanal kuyruğuna verilmiş aday NPC'ye tekrar satılamaz.
6. **Mevcut ödeme hattındaki değişiklik:** `Director.SettleDive(summary)` / `RecordingWorldBinding` dalış sonunu adayı sabitlemek için kullanır. P3.2'de burada doğrudan kredi verilemez; NPC işlemi gerçek ödeme servisini çağırır. Otomatik av satışı yolu varsa aynı şekilde aday oluşturma ile değiştirilir. Eski doğrudan ödeme ile yeni NPC yolu aynı anda açık bırakılmaz.
7. Disk hatasında ürün tüketilmiş/para kazanılmış başarı mesajı verilmez; tek işlem geri alınır veya aynı kimlikle yeniden denenebilir hata olarak tutulur. Tekrar deneme yeni av/kayıt kimliği yaratmaz.
8. Satın alma ve tahsis aynı NPC doğrulamasından geçer. Ortak eşya aynı anda birden fazla dalgıca takılmaz. P3.1 kamera görünümü ile P3.2 satın alma sonucu aynı loadout üzerinden birleşir.

Kabul: uzaktan istek, yanlış NPC, iki oyuncunun aynı av/kaydı satması, eski UI teklifi, disk hatası ve yeniden açma denenir. P3'te NPC'ye gitmeden doğrudan kredi hata sayılır; P4.2 kanal ödemesi yalnız doğrulanmış PC yayınının günlük sonucudur.

### Fiziksel onarım sunumu — P4.8 uygulama öncesi sözleşme

Ayrıntılı eylem akışı [EXPERIENCE_DESIGN](EXPERIENCE_DESIGN.md) bölüm 4'tedir. R01 eski onarım kimliklerinin görünür anlamı, R02 her tamamlanan tahtanın ana grup veya kalıcı alt-slot karşılığı için açık kararlardır. Aşağıdaki tek ana katkı transaction'ı mevcut varsayımdır; R02 alt-slot seçilirse şema ve eski mask göçü uygulamadan önce yeniden yazılır. Tamamlanan tahtanın kayıttan kaybolması veya yeniden katkı/para yaratması kabul değildir.

13 Ekim 2026 kullanıcı kapsamı: üç mevcut onarım kimliği ve kampanya maskesi korunur; gövde tahta/çivi, motor/tank kendi parçalarıyla sunulur. [Deneyim planındaki](PLAYER_EXPERIENCE_EXPANSION.md) taşıma/yerleştirme/darbe eylemi yeni bir onarım veya ekonomi otoritesi kurmaz.

Host parça kimliği/tek taşıyıcı, yakınlık, etkin oyuncu, Closing kapısı ve tek çalışma yuvasını doğrular. Son kabul edilen darbe tek tüketim + katkı + kayıt sınırıdır; iptal/kopma öncesi sunum parçayı tüketmez. Tamamlanmamış eylemin nesnesi mevcut emanet/yeniden erişim kuralına döner; kaybolmaz veya ikinci kopya yaratmaz. Önceden tamamlanan katkı eski 2/3 kampanyada aynı mesh durumunu üretir. İki oyuncu aynı parçayı veya yuvayı kullanınca tek katkı; request replay ikinci tüketim yaratmaz.

R11 açık geçiştir: mevcut Found/Purchased yolları edinme anında `TryContributeBoatPart` çağırır. Fiziksel onarım için tekil malzeme edinimi ve final katkı ayrılmalı; öneri satın alımda tek fiyat, final tamirde yalnız tüketim/katkıdır. Kullanılmamış malzeme/save göçü ve iki farklı replay alanı Mert/Mehmet/Utku tarafından uygulama öncesi kesinleşir; bu plan mevcut ödeme zamanını kodda değiştirmez.

Mehmet hareket/el/uzak sunum ve host etkileşimi, Utku nesne/yuva/collider, Mert model/ses ve kalıcı katkı bağlantısı sahibidir. API ve geçici eylem şeması uygulamadan önce üç alan için kaydedilir; bu plan geleceğin API'sini mevcut kodda uygulamaz. Görsel mesh, ses ve animasyon ticari/ilerleme otoritesi değildir. Prep/Return toplama kararı #157'de, fiziksel tamir P4.8'de takip edilir.

### Sandal tamiri ve yolculuk — P3 taslak

Mehmet hareket/koltuk, Utku rota/çevre, Mert onarım/envanter/sefer/kayıt sahibidir. Aynı sandal prefabı ve sahneye sırayla bağlanırlar; üç ayrı sandal otoritesi kurulmaz.

1. Onarım ve seyahat ayrı durumlardır. Yeni kampanyada `BoatRepairState=Broken`; üç sabit parçanın her biri en çok bir kez katkı olur. Parça sahipliği/mesafesi/onarım noktası hostta doğrulanır; tüketim + katkı + kayıt atomiktir.
2. Parçalar başlangıç kasabası/kumsalından ücretsiz bulunabilir veya balık geliriyle satın alınabilir. Eksik kalem yeniden edinilebilir; tüketilen kalem veya ücretsiz parça döngüsü satılıp para çoğaltamaz. Son parça `Repaired` yapar; P3 yakın rotasına yeterlidir.
3. Onarım malzemesi ve kilitli sefer, normal av/ekipman sistemine ikinci otorite yaratmaz. Dünya parçaları tekil kimlikle envantere/onarım verisine bağlanır; genel crafting gerekmiyor.
4. `BoatTripState` küresel `SessionState`'ten ayrıdır. Kıyıdan dalan oyuncular ile sandal seferine katılanlar aynı DiveId içinde olabilir. Kıyıdan her suya giriş veya sandal varışı yeni dalış başlatmaz.
5. Host koltuğa yakınlık, tek oyuncu/koltuk, azami dört yolcu, hazır durumu, tamir ve rota kilidini doğrular. Sabit rota hareketini host yürütür; yolcular koltuk bağlantı noktalarına göre eşlenir. Hareket sırasında inme reddedilir.
6. İlk binen oyuncu sefer sorumlusu olabilir; yalnız doğrulanmış yolcu rota seçer/başlatır. Yetki kopmada yaşayan yolcuya devredilir. Bu sadece sandal kontrolüdür, ağ host devri değildir.
7. Demirleme noktasında sefer grubu korunur. Dönüş için etkin sefer dalgıçları tekrar binmiş olmalıdır; kıyıdan bağımsız dalan oyuncu yanlışlıkla bu gruba eklenmez. Pasif/kopan kişinin engeli temizlenir; diğer etkin dalgıç geride bırakılmaz.
8. Boş sandalı geri çağırma/otomatik iskeleye döndürme ancak etkin sefer dalgıcı kalmadığında mümkündür. Tekrarlı çağrı ikinci sandal üretmez. İskelede bekleyen oyuncular boş araca yeniden erişebilir.
9. Sandala çıkış nefes almayı sağlar fakat tüpü tamamen doldurmaz; kalıcı güvenli dönüş ve satış hakkı kıyı/iskele sınırından gelir. Herkes pasifse D07, host koparsa D06/D08 uygulanır.
10. Son tamamlanmış kampanya kaydı tamir/menzil/açılmış rota durumunu tutar. Hareket hâlindeki sefer yeniden yüklenmez; kampanya açılınca sandal iskelede ve koltuklar boştur. Tamamlanmamış dalışın avı kayda taşınmaz.

Kabul: solo üç parçayla onarım, iki kişinin aynı parçayı eklemesi, dört koltuk, gidiş/dönüş, seyahatte kopma, dalgıç suda iken geri dönüş reddi, boş sandal çağrısı ve tekrar açma. Yerel testten sonra en az iki bilgisayardaki dört süreçte denenir.

### Bekleyen eşya, onarım ve kayıt uyumu — P3 taslak

- Mevcut kayıt yalnız host loadout'unu koruyan uygulama sınırına sahiptir ([14 Eylül kaydı](../reports/P3-WIP-HANDOFF.md)). Plan 3.0, bütün bu ek verinin zaten kaydedildiği iddiası değildir.
- Yeni şema; bekleyen av/kayıt, itemInstanceId başına tek taşıyıcı/emanet, ortak ekipman sahipliği, tamamlanmış onarım kalemleri, sandal seviyesi/rota açılımı ve consumed/paid/sold kimliklerini taşır. P4 alanları gerektiği fazda eklenir.
- Guest bağlantı ID'si kalıcı oyuncu kimliği sayılmaz. Kopmada/yeniden açmada ona bağlı korunan av ve ortak ekipman kasaba emanetine serbest bırakılır; yeni bağlantı ID'sine kendiliğinden tahsis edilmez. Tekrar tahsis host onayından geçer. Host'un mevcut yükleme davranışı korunur.
- Satılmayan taşınan av kapasite tüketir. Sonraki dalışa götürülürse aynı eşya aktif dalış riskine geçirilir; kasabada ikinci güvenli kopyası bırakılmaz. D07 kaybı tamamlanmış başarısız dalış kaydında işlenir. Host çökmesinde son tamamlanmış kontrol noktasına dönüş sınırı korunur.
- Eski schemaVersion için kontrollü göç yapılır: para/ödenmiş kimlikler/ekipman korunur; bulunmayan onarım başlangıçta bozuk, yeni bekleyen listeler boş olur. Ödenmiş eski kayıtlar NPC'de tekrar aday olamaz. Bozuk dosya yeni kampanya gibi sessizce sıfırlanmaz.
- Her şema değişikliğinde eski kayıt + yeni kayıt, başarısız yazma, host yeniden açma ve guest tahsis regresyonu gerekir. Gerçek API ve göç değişikliği ayrıca uygulanıp test edilmeden sözleşme tamamlandı yazılmaz.

### P3.2-C uygulama notu — NPC hizmetleri, bekleyen teslim, kamera, sandal parçaları (#62)

Bu bölüm taslak değil, kodda olanı yazar; doğrulanan/doğrulanmayan ayrımı PR açıklamasındadır. Şekiller `Assets/DeepDive/Core/P3TownContracts.cs`, kurallar `Assets/DeepDive/Economy/`.

1. **Üç hizmet ve sahne.** `TownServiceCatalog`: `shop-equipment` (EquipmentShop), `buyer-fish` (FishBuyer), `buyer-recording` (RecordingBuyer); anchor id'leri `anchor-shop-equipment` / `anchor-buyer-fish` / `anchor-buyer-recording`, mesafe 3 m. `ServicePointAnchor` NPC'leri **DiveTestArea kumsalındadır** (PR #65'ten beri `SessionNetworkAdapter.SceneForPhase` yalnız Lobby için PrepArea, Prep/Dive/Return için DiveTestArea yükler; hizmet kapısı sahneye değil faza bağlıdır, Dive dışında açık). Üçü de kumsal şeridinde, Utku'nun `Beach_TownGate` işaretinin 3 m doğusunda, 2,4 m aralıkla ve suya (+z) bakar; konum kapıdan setup sırasında türetilir, sabit koordinat değildir. PrepArea'da hiç anchor kalmadı. Sahne `DeepDive/P3.2/Dive test area: town service NPCs` menüsüyle (idempotent, yalnız ekleme) kurulur; menü `Beach_TownGate` yoksa çalışmayı reddeder. NPC'ler ilkel yer tutucudur, gerçek NPC sanatı sonraki geçiştir. **Bilinen engel:** yüzen oyuncu kumsala kendi başına çıkamıyor (Surface modunda yukarı girdi kesilir, ayak en çok 6,30'a çıkar; sığ rampanın ayağı 6,80-7,21). Smoke'lar bu yüzden oyuncuları Return'de rampa tepesine `NetworkPlayer.Teleport` ile koyar ve bunu `townLandingTeleported` alanıyla raporlar; su→kara çıkışı doğrulanmış sayılmaz. Sahnedeki tanım katalogla id **ve tür** olarak eşleşmezse (`TownServiceCatalog.Matches`) işlem reddedilir.
2. **Etkileşim.** Mehmet'in seam'i (`ServiceInteractionAuthority`) mesafe/nişan/sahiplik doğrular; `TownServiceHandler` ekonomi tarafını uygular. Balık alıcısı / kayıt alıcısı: etkileşen oyuncunun elindeki tüm bekleyen ürünleri teslim alır ve öder. Ekipman dükkânı: oyuncuya menzil içinde açık bir **dükkân oturumu** verir; `EconomyPurchaseAuthority` (satın alma RPC'si) oturum yoksa veya oyuncu menzilden çıktıysa `NotAtShop` döner. Dalış başlayınca/oyuncu uzaklaşınca oturum kapanır.
3. **PendingTurnInState.** Dalış sonu artık para vermez: `EconomyManager.QueuePreservedCatches` güvenli dönen avı, `TryQueueRecordingTurnIn` (eski `TryRewardRecording`) kaydı bekleyen ürün yapar; eski doğrudan ödeme yolu kaldırıldı, ikisi aynı anda açık değildir. Kayıt fiyat için gereken alanları (tür/kalite/ağırlık) kopyalar; çünkü envanter bir sonraki dalışta av kayıtlarını unutur. Taşıyıcı oyuncu ya da **ortak emanet**: taşıyıcı yalnız kendi ürününü, emanet herkes tarafından teslim edilebilir; ikinci teslim `NothingToTurnIn` alır, tek ödeme olur.
4. **İdempotency.** Ürün başına tek kimlik (`SoldCaptureIds` / `PaidRecordingIds`); ayrıca `(playerId, requestId, işlem türü)` yeniden oynatma önbelleği — işlem türü anahtarda olduğundan satın alma RPC'sinin ve etkileşimin bağımsız sayaçları çakışmaz. Ödeme + ürün tüketimi + save tek işlemdir; disk hatasında hepsi geri alınır, `SaveFailed` önbelleğe alınmaz (aynı requestId sonra yeniden denenebilir). Ortak para eksiye düşmez.
5. **Temel kamera.** `camera-basic` (yuva `camera`, seviye 1, fiyat 150) ayrı satın alınan üründür, varsayılan sahiplik yoktur. v1'de ekipman "instance" = oyuncu başına tek SKU (`AlreadyProcessed` ikinci kopyayı engeller); Mehmet `LoadoutState` + `DiverEquipmentRules.OwnsEquipmentSlot(...,"camera")` ile çözer, başka oyuncunun loadout'u uygulanmaz.
6. **Sandal onarımı.** Sabit tekne `boat-1`, üç parça: `boat-part-hull`, `boat-part-engine`, `boat-part-fuel-tank` (**Utku'nun dünya anchor'ları tam bu kimlikleri kullanmalı**). Ücretsiz parça: World/etkileşim katmanı geçerliliği doğruladıktan sonra `BoatPartClaim.TryClaimFound(player, partId, requestId)` çağırır; satın alma: dükkândan parça başına 120. İkisi aynı ilerleme durumunu ilerletir; her parça en çok bir kez katkı olur (bulunmuş parça sonradan satın alınmaz/ücretlendirilmez), katkı parçayı tüketir — satılamaz. 0 parça Broken, 1–2 InProgress, 3 Repaired. Sandal hareketi/koltuk/rota P3.3'tür.
7. **Kayıt şeması v2.** `EconomySaveData` v2: bekleyen ürünler + tamamlanmış parça kimlikleri. v1 dosyalar yüklenir (bekleyen boş, sandal bozuk); gelecekteki/bilinmeyen sürüm reddedilir ve mevcut durum korunur. Diskteki ödenmiş kimlik asla bekleyen olarak geri gelmez. Host dışındaki taşıyıcıların ürünü kayıtta ortak emanete çevrilir (guest bağlantı ID'si kalıcı kimlik değildir).
8. **Bilinen sınırlar (karar gerektirir).** (a) Bekleyen ürün çantada tutulmaz: kapasite tüketmez ve sonraki dalışa risk olarak taşınmaz — yukarıdaki taslaktaki "taşınan satılmamış av kapasite tüketir" maddesinden bilinçli sadeleştirme, ekiple netleşmeli. (b) Kayıt yalnız host'un loadout'unu saklar (D06): guest'in satın aldığı kamera oturum içinde geçerlidir, yeniden açmada geri gelmez. (c) Dükkân arayüzü IMGUI yer tutucudur.


### P4.6-B uygulama notu — fiziksel dükkânlar (#139)

Rapor: `docs/reports/P4-6-SHOPS.md`. Dört hizmet noktasının (`ServicePointAnchor`) her biri çalışma anında `Composition/TownStorefront` ile bir dükkân alır: tezgâh (tek collider), tabela, müşteri noktası (anchor'dan 1,7 m önde), gece feneri. Dükkân anchor'ın **çocuğudur**, sahne dosyası değişmez; World anchor'ı taşırsa dükkân onunla gider, anchor altında `Storefront` adlı yazılmış bir bina varsa yer tutucu çekilir. Hizmet kimliği/mesafe/kural değişmez (host `TownServiceHandler` + `ServiceInteractionRules`); dükkân yalnız fiziksel yüzdür. Fener, `CoastalAtmosphere` ile aynı ortak gün kaynağından okur.

### P3.3-C uygulama notu — sefer state machine, kayıt, harita (#66)

Bu bölüm taslak değil, kodda olanı yazar; doğrulanan/doğrulanmayan ayrımı PR açıklamasındadır. Şekiller `Assets/DeepDive/Core/P3BoatTripContracts.cs`, kurallar `Assets/DeepDive/Trip/`. Mehmet'in #75'i (koltuk/binme/hareket) ve Utku'nun #76'sı (iskele/rota/world↔map) bu commit'te henüz yok; bu not yalnız Mert'in bağımsız tamamladığı katmanı kapsar.

1. **Sabit kimlikler.** `boat-1` (#62'den), tek yakın rota `route-near-1`, dört koltuk `seat-0`..`seat-3`. Dock/anchor/route dünya verisi Utku'nundur; Core yalnız stabil anchor **id**'lerini tutar (`DiveRouteDefinition.DepartureDockAnchor`/`AnchorPointAnchor`), `ServicePointDefinition.WorldAnchor` ile aynı gerekçeyle — Core UnityEngine'den bağımsız kalır.
2. **Faz makinesi.** `Docked → Outbound → Anchored → Inbound → Docked`. Otorite `BoatTripManager`'dadır (host-only); ikinci bir otorite açılmaz. `BoatBoarding` (Mehmet'in koltuk doğrulaması → `TryBoard`/`TryDisembark`) ve `BoatRouteProgress` (onun hareket kodu fiziksel varışta → `ReportArrival`) `BoatPartClaim`'in Bind/Unbind deseniyle birebir aynı. Binme/inme `Docked` ve `Anchored`'da açık (demirlemede dalıp geri binmek sefer partisini bozmaz, yalnız koltuğu boşaltır); hareket sırasında kapalı. Yalnız sefer sorumlusu başlatır/geri çağırır; kopmada sahiplik bağlı bir yolcuya devredilir, kimse kalmazsa boşalır. Boş demirlemiş sandal kendini otomatik geri çağırır.
3. **Kayıt/save-load.** Yeni bir save alanı **yok**. `BoatTripState` hiç serialize edilmez — CONTRACTS zaten "hareket hâlindeki sefer restore edilmez" diyor, ve v1'in tek rotasının gerçek kilidi `BoatRepairState.Status==Repaired`, ki bu #62'nin `EconomySaveData` (şema v2, `BoatPartIds`) ile zaten kalıcı. `BoatTripManager` taze bir örnekte zaten `Docked`/koltuklar boş durumundadır; `ResetToDocked()` bunu açık/test edilebilir kılar. Bilinçli karar: ikinci bir rota veya sefer ödülü (P4.3) gelmeden yeni save alanı açılmayacak — gelirse burası güncellenir.
4. **Harita.** `BoatMapPresenter.BuildIcons(tripState, dock, anchor?, liveBoat?)` saf hesaplama: `Docked`'ta sandal dock'ta, `Anchored`'ta anchor'da (Utku'nun verisi varsa), `Outbound`/`Inbound`'da yalnız Mehmet'in onayladığı canlı konum varsa gösterilir — hiçbiri yoksa ikon **gizlenir**, asla enterpolasyonla tahmin edilmez (CONTRACTS: "Mehmet onaylı oyuncu/aktif tekne konumu"). Girdi/çıktı zaten normalize map-space (`MapIcon.MapX/MapZ`); world↔map dönüşümü tamamen Utku'da kalır, UI'da tekrarlanmaz.
5. **Bilerek yapılmayanlar.** `BoatTripPlayerSync` (ağ senkron aynası) yazıldı ama NetworkDiver prefab'ına/Composition'a bağlanmadı — Mehmet'in oyuncu/prefab otoritesi alanı. Gerçek dock/koltuk/rota dünya nesneleri veya bunların yer tutucusu kurulmadı — Utku'nun alanı, "final" gibi davranacak bir taklit yapılmadı. Gerçek iki süreçli board/sail/return smoke #75+#76+bu iş integration'da buluşunca yapılacak.

### P3.3-B uygulama notu — iskele/rota/world↔map (#76)

Bu bölüm taslak değil, kodda olanı yazar. Yukarıdaki P3.3-C notunun "Utku'nun #76'sı bu commit'te henüz yok" boşluğunu kapatır. Dünya verisi `Assets/DeepDive/World/Map/` ve `Assets/DeepDive/World/Boat/`, sahne yazımı `Assets/DeepDive/World/Editor/DiveTestAreaRouteSetup.cs`, sahne `DiveTestArea`. Mehmet'in #75'i (koltuk/binme/hareket) bu commit'te hâlâ yok; bu not yalnız Utku'nun teslim ettiği katmanı kapsar.

1. **Sabit kimlikler.** `route-near-1`, `dock-town-1`, `anchor-near-1` — hepsi Core'un sabitlerinden okunur, ikinci kez literal yazılmaz. `region-near-1` bilinçli olarak Core'da **değildir**: P3.3'te tek bölge var, hiçbir şey onu kalıcılaştırmaz ve üç kişinin paylaştığı sözleşmeye bir hata ayıklama etiketi eklemek kimsenin ihtiyacı olmayan bir değişiklik olurdu.
2. **World↔map dönüşümü.** Aritmetik `DiveRegionBounds` (saf `readonly struct`, UnityEngine sahne sorgusu yok); sahnedeki karşılığı `DiveRegionField` — yalnız yazılmış extent'leri tutan ince kabuk. **Presenter değildir:** `MapIcon` üretmez, UI/Composition/netcode yüzeyi yoktur. Sahnede tam bir tane bulunur; ikincisini `TryFind` seçmek yerine reddeder. Bölge suyun tüm footprint'ini kapsar, dışındaki nokta **clamp edilmez, reddedilir** (yanlış cevap cevapsızlıktan kötüdür). Harita ekranı ve ikon otoritesi Mert'te kalır; dönüşüm UI'da tekrarlanmaz.
3. **Rota ve demirler.** `DiveRoutePath` bir rotanın dünya geometrisidir: kardeş sırası rota sırasıdır, noktalar world-space'tir, `TryFind` id'yi tam eşler ve "sahnedeki tek rota"ya düşmez. `RouteAnchor` konum + kimlik + binme noktasıdır; sefer fazı taşımaz (o Mert'in `BoatTripState`'i), hareket etmez (o Mehmet'in mover'ı). İkisi de authored scenery olduğundan `NetworkObject`/`NetworkBehaviour` taşımaz.
4. **Sahne.** `DeepDive/P3.3/Dive test area` menüsü `Dock_Town`, `Dock_Town_Anchor`, `Route_Near` (`WP_0..WP_2`), `Anchor_Near` + `Boarding` ve `DiveRegion` nesnelerini yazar. Hiçbir şeyi silmez, eksiği yaratıp var olanı yerinde ayarlar ve `ApplyAndVerify` ikinci koşunun dosyayı byte-aynı ürettiğini kanıtlar. On yazar-zamanı guard'ı var. İki şeyi bilinçle yapmaz: iskele **ikinci bir güvenli dönüş üretmez** (dönüş pad'inin 0.25 m kuzeyinde biter; `SafeReturnZone` tek otorite kalır) ve demirlemede kara yapmaz (gerçek su, altında 8 m). `WaterField`/`SwimVolume` açılmaz; su sınıflandırması yalnız okunur.
5. **Core binding.** `DiveRoutePath.ToDefinition()` Core'un `DiveRouteDefinition`'ını üretir: sabit id'ler + Mehmet'in donmuş nominali `OutboundSeconds=8`, `InboundSeconds=8`. Core **okunur ve construct edilir, değiştirilmez**. World tarafında hız/süre hesabı yoktur — mover kendi hızını yürüdüğü waypoint'lerden türetir; rota uzunluğundan saniye üretmek "tekne ne kadar hızlı" sorusuna ikinci bir cevap olurdu. Bilinmeyen veya yarım yazılmış rota tarif edilmez, reddedilir. Anchor id'leri path başına serialize edilmedi: alan eklemek sözleşmenin zaten sabitlediği değerleri yazmak için sahneyi yeniden kaydetmeyi gerektirirdi — ikinci rota (P4.3) bunu gerektiren fazdır.
6. **Bilerek yapılmayanlar.** Map UI, ikon otoritesi ve kayıt katmanı Mert'te; koltuk/binme/hareket ve onaylı canlı konum Mehmet'te. Rota path'ini mover'a bağlayan Composition dikişi kurulmadı — Mehmet'in alanı, "final" gibi davranacak bir taklit yapılmadı.
7. **Henüz test edilmedi.** Kanıtın tamamı EditMode'dur (628/628, 19'u üretilmiş sahneyi okuyan rota sahne testi). Gerçek iki süreçli/iki bilgisayarlı **binme → sefer → dönüş smoke'u yapılmadı**: dalgıç rig'i, Mehmet'in mover'ı ve ekip gerekiyor. #75 + #76 + #66 integration'da buluşunca yapılacak; o gün gelene kadar bu satır "doğrulandı" sayılmaz.

### P3.3-C harita UI uygulama notu (#66, kalan kısım)

Kod: `Assets/DeepDive/Trip/BoatMapPresenter.cs` (saf), `Assets/DeepDive/Composition/BoatMapView.cs` (IMGUI, `M`). Kanıt: `docs/reports/P3-3-TRIP-MAP-SMOKE.md`.

1. **Simgeler.** `dock`, `boat-1`, `player-<clientId>` (yalnız bağlı, bölge içi oyuncular) ve `boat-return`. Başka hiçbir kimlik üretilmez (balık/boss/keşfedilmemiş yer yok).
2. **Dönüş işareti.** Yalnız `Anchored` fazında ve yerel oyuncu sandalda değilken, sandalın onaylı konumunda. `Docked`'ta iskele simgesi zaten hedeftir; sefer hâlindeyken sabit işaret sandalın eski yerini gösterirdi.
3. **Girdiler.** Faz + sandal pozu: `BoatTripPlayerSync` aynası (Mehmet); oyuncu konumu: host-otoriter `NetworkPlayer` transformu; dönüşüm: `DiveRegionField.TryWorldToMap` (Utku). Bölge dışı konum çizilmez (kenara sıkıştırılmaz); `Outbound/Inbound`'da yayımlanmış canlı poz yoksa sandal çizilmez.
4. **Kayıt.** Yeni alan yok; sefer serialize edilmez, yeniden açılışta sandal iskelede ve koltuklar boş.

### P4.6-A sürekli dünya günlük döngü düzeltmeleri — #170

`FishDiveLifecycleBinding`, dünya yeniden yüklenmediği için önceki sahne-yükleme yaşam döngüsünü mevcut authored balıklar üzerinde sürdürür: host, ilk dalışın başlangıç nüfusundan sonraki benzersiz DiveId'de sahne balıklarını yeniden spawn eder. Aynı dalışta av hemen yenilenmez. Sahne avı despawn'da saklanır/görünmez/çarpışmaz; sonraki spawn claim/sağlık/hareketi sıfırlar. Dinamik avın silinmesi korunur. Yeni tür/habitat/spawner otoritesi veya oyuncu seyahat teleport'u eklenmez. Ağ uyumu `DeepDive-P4-2` gerektirir.

`NetworkBoatController.TryBoardNearest` fiziksel binmede 2,75 m yakınlık kapısını herhangi bir authored koltuk noktasına göre kontrol eder; ardından host en yakın **boş** koltuğu seçer. Yakındaki koltuğun dolu olması oyuncuyu tekneden uzak saymaz; böylece aynı kuru iskeleden dört koltuğa da binilebilir. Menzil, onarım, sabit koltuklar, Docked/Anchored kapısı ve `BoatTripManager` otoritesi korunur. İstemci koltuk veya yakınlık sonucu seçmez.

18 Ekim nüfus/görsel eklemesi: `CoastalFishPopulationSetup` mevcut `Fish_SeaBass` nesnesini koruyup 14 ayrı levrek sahne nesnesi yazar. Her birinin Unity tarafından üretilmiş ayrı NGO hash'i, mevcut host AI/sağlık/av/çekim yolu vardır; `FishDiveLifecycleBinding` hepsini sonraki dalışta yeniler, aynı dalışta tüketilen avı geri getirmez. Sahne düzeni değiştiği için protokol **DeepDive-P4-3** oldu; önceki build'ler birlikte bağlanamaz. `BoatHullPresentation` yalnız Motorboat kökünde `BoatArt/TripoMotorboat/MotorboatVisual` prefabını kullanır; koltuk, rota, hareket, satın alma ve save otoriteleri değişmez. Model collider/NetworkObject içermez. Başlangıç sandalı ve araştırma teknesi ayrı görünümlerini korur.

### Kamera, derinlik ve rota gelişimi — P4.3 taslak

18 Ekim FBX kiti: beşer `sea_bass`/`tuna`/`red_snapper`, toplam 15 authored balık. İki yeni tür mevcut zıpkın/av/çekim/ansiklopedi yolundan geçer; başlangıç fiyatları mevcut levrekle aynı 120/av ve aynı kalite tarifesidir. Save şeması değişmez, sabit tür kimliği kullanılır. Yeni ağ protokolü `DeepDive-P4-4` aynı sahne düzeninde farklı tür tanımlarını eski build ile karıştırmayı engeller. `SuppliedTownArt` yalnız görsel çocuklar ekler; mevcut hizmet/yatak/depo/PC collider ve host mesafe/onay kuralları korunur. Başlangıç ahşap sandalının görseli `SuppliedKit/Rowboat`, motorbot Tripo görseli ve araştırma teknesi ayrıdır.

1. Mert equipmentId/seviye/fiyat/görünüm/yeteneği tek katalogda tanımlar. Mehmet kuşanma/elde model ve tüp/palet/çanta etkisini, Utku kamera menzil/düşük ışık doğrulamasını uygular.
2. Kamera 1 menzil artışı, kamera 2 düşük ışık yeteneği verir. İstemci kendi ekipman seviyesini, ışık gücünü veya kaliteyi seçemez; host tahsis edilmiş ekipmandan çözer. Işık açısı/mesafesi/görüş denetimi diğer kayıt koşullarıyla birlikte çalışır.
3. Utku aynı regionId altında kıyı/resif/derin kesim ve toplam üç deniz demirlemesi sağlar. Mert sandal/motorlu/araştırma teknesi sahipliğiyle rotayı açar; Mehmet aktif gövdeyle yolculuğu yürütür. İkinci bölge açılma sistemi kurulmaz.
4. Rota ilerlemesi ve dalgıç kapasitesi ayrıdır. UI yaklaşık derinliği, rota kilidini ve önerilen ekipmanı gösterir; büyük kamera tek başına derinlik erişimi değildir. Denge metre/fiyatları [oyun akışındaki](GAMEPLAY_LOOP.md) taslaktan testle ayarlanır.

**Uygulama (#108, P4.3-B2 — rotalar, reef/deep, uygunluk, keşif okuması).** Kod: `Core/P3BoatTripContracts.cs`, `World/Boat/`, `World/Depth/DepthBand.cs`, `World/Map/ExplorationCellAuthority.cs`, sahne `World/Editor/DiveTestAreaReefDeepSetup.cs`.
1. **Core.** `DiveRouteDefinition.RequiredVehicleClass { get; }`; eski 5 parametreli ctor açıkça `Rowboat` verir. `default(DiveRouteDefinition)` = id'ler null, sınıf `None`; `None` hiçbir araca izin vermez. Yeni rota kimlikleri `BoatTripIds.ReefRouteId = "route-reef-1"`, `DeepRouteId = "route-deep-1"`; anchor'lar `anchor-reef-1`, `anchor-deep-1` (`DiveRouteAnchors`, World).
2. **Rotalar.** near → `Rowboat` (8 s, P3 değerleri aynen), reef → `Motorboat` (28 s), deep → `ResearchBoat` (52 s). Saniyeler araçtan bağımsız base süredir; araç çarpanı #107'dedir. Üç rota aynı yanaşma ve liman kapısını (WP_0/WP_1) paylaşır. Tanım verisi her `DiveRoutePath` bileşeninde sahne script'iyle yazılır; World'de routeId→sınıf tablosu yoktur. Okuma yolu: `DiveRoutePath.TryGetDefinition(routeId, out def)` (sahnedeki path, tam id, ikinci tablo/otorite yok). Trip seam'i ve Composition adaptörü Mehmet'tedir.
3. **Uygunluk (World, saf).** `DiveRouteEligibility.IsEligible(def, activeClass)` = `activeClass >= RequiredVehicleClass`. `None`, tanımsız enum değeri ve boş rota id'si her iki tarafta da reddedilir. Rota×araç matrisi yoktur.
4. **Bantlar.** `DiveDepthBands` tek yerdir: shallow 0–8 (donmuş; tam 8.0 shallow), reef (8, 20), deep 20–35, 35 üstü `""`. `RecordingCameraRules.DarkDepthMetres = DiveDepthBands.DeepMaxDepth`; davranış birebir aynıdır (testle sabit). `DiveDepthBandSet.surfaceY` bilinen borç olarak duruyor: yeni okuyucusu yok; P4.4'te `WaterDepth`'e taşınır.
5. **Bölge.** Tek bölge `region-near-1`, x -15..15, z -15..65 → 6×16 = 96 hücre. Eski 36 hücre id'si ve kayıtları aynen geçerli, harita `u` değişmez, `v` yeniden ölçeklenir. Tek `SwimVolume` yerinde büyür (yalnız transform; merkez (0,-9.5,25), ölçek (30,35,80), yüzey y 8). Reef rafı 16 m, deep havza 34 m; kuzey/doğu/batı duvarları suyu çevreler; kıyıdan yüzme serbesttir. `WaterSurface_North` reef/deep demirlemelerinin üstünü kapatır.
6. **Hücre bandı: en derin kazanır.** Shallow < Reef < Deep. `TryObserve` ve `TryRestore` max(mevcut, gelen) uygular, bant asla düşmez. Derinleşme keşif olayı değildir; revision yalnız gerçek değişimde artar. Restore sırası sonucu etkilemez. Eski kayıtlar (yalnız shallow/"") göçsüz açılır.
7. **Reef keşfi okuması.** `ExplorationCellAuthority.HasDiscoveredCellInBand(DepthBandIds.Reef)`: keşfedilmiş ve bandı tam eşleşen hücre var mı. Ek bool saklanmaz; World tekne açmaz ve para bilmez.
8. **Bilinçli olarak açık.** Büyük gövde yanaşması (H, #107): ortak WP_0 (z -0.4) yalnız sandala uyar; ölçülen kısıt motorlu ≥ z 0.5, araştırma ≥ z 2.0 (iskele ucu z -3.5, boşluk 0.5). World, reef/deep rotalarını liman kapısından sonra en büyük gövdeyle süpürerek doğrular. `BoatTripManager` reef/deep'i henüz kabul etmez (#109/#107 seam'i). `BoatMapView` kare çizer; orantı düzeltmesi bu işte yok. Gerçek iki süreçli sefer smoke'u yapılmadı.

### Harita ve kalıcı keşif — P3.3 / P4.1 taslak

Mehmet onaylı oyuncu/aktif tekne konumunu, Utku dünya-harita dönüşümünü/keşif olayını, Mert UI ve kayıt katmanını sağlar. Host yalnız gerçekten erişilmiş hücre/yerleri açar; istemci tüm haritayı açılmış gönderemez. Tekne değişince ikon yeni activeBoatId'ye bağlanır. Oyuncu/tekne ikonları keşif örtüsünün arkasında navigasyon sağlar; gizli balık/boss konumunu yayınlamaz. Keşif/ansiklopedi ödülü sabit kimlikle bir kez verilir; harita tekrar açmak ödül değildir.

### Gün sonu ve uyku işlemi — P4.1 taslak

1. Mert tek CampaignDayState otoritesidir; istemciler host saatini gösterir. Uyku isteğini Mehmet gerçek oyuncu/yatak/yakınlık/etkin durumdan doğrulatır. Aynı yatağı iki oyuncu kullanamaz.
2. En az bir etkin bağlı oyuncu ve hepsinin uyuması erken kapanış koşuludur. Kopan/pasif oyuncu kümeden çıkar; etkin oyuncu yokken gün üretilemez. 00:00 uykuya bakmadan Closing başlatır.
3. Closing yeni ticaret/yayın/seyahat isteğini kilitler; hostça önceden kabul edilenler tamamlanır. Açık dalış sonuçları D07 ve güvenli alan kontrolüyle tek kez kapatılır. Güvenli av korunur; deniz/tekne/dış demirlemede kalan yük güvenli sayılmaz.
4. DaySummary ve yeni sabah kanal sonuçları, nextDayId ve ödeme kimlikleri tek kalıcı işlemde yazılır. Yazma başarısızsa ertesi sabah başarı gibi açılmaz; aynı closeId ile tekrar denenir. Yeniden açma para/gün/sponsor ödülünü çoğaltmaz.
5. Hava/olay tohumu aynı gün için sabittir. Host kopması son sağlam kontrol noktasına döner; istemcinin bilgisayar saati ödül veya gün ilerlemesi kaynağı değildir.

**Demo gün profili — #405 (D01).** Kod: `Core/P4DayProfile.cs`. Saatler, hız ve gün sayısı tek yerden, `DayProfile` üzerinden okunur. `FullGame` eski değerlerdir (08:00–00:00, 20 gerçek dakika, son gün yok). `Demo` `-demo` argümanıyla açılır: 09:00–22:00, 1 oyun saati = 3 gerçek dakika (uyunmazsa gün 39 dakika), uyarılar 20:00 ve 21:00, son gün 4. Misafir kendi argümanına değil hostun `DayProfileCode` değerine bakar. Demo kaydı ayrı dosyadadır (`deepdive-demo-campaign.json`).

22:00 kuralları (kapanış sırası yukarıdakiyle aynıdır, yalnız saat değişir):
- **Denizdeki ekip:** Güvenli dönmemiş oyuncunun o dalıştaki avı kaybolur, güvenli dönenin avı korunur. Teknede veya dış demirlemede olmak güvenli dönüş sayılmaz. Ekipman ve tekne kalır. Kayıp sayısı bütün oyunculara aynı günlük özetten gider.
- **Devam eden kayıt:** 22:00'dan önce durdurulmamış kayıt sayılmaz. Durdurulmuş kayıt, çeken oyuncu güvenli döndüyse korunur.
- **Bekleyen yayın:** 22:00'dan önce kabul edilen yayın o kapanışta sonuçlanır ve ertesi sabah görünür; dördüncü günün yayını beşinci sabaha yetişir. Kapanış başladıktan sonraki istek `DayClosing` ile reddedilir.
- **Erken uyku:** Kalan süre ertesi güne eklenmez; sonraki gün yine 09:00'da tam gün başlar. Dört günün üst sınırı 156 gerçek dakikadır.
- **Beşinci sabah:** Dördüncü kapanıştan sonra faz `Morning` → `Finished` olur. Saat 09:00'da durur; satış, yayın, sefer, uyku ve yeni dalış kapalıdır. Bitmiş kayıt diskten yine `Finished` açılır. Sonuç ekranı (#407) `DayEngine.IsFinished` / `DayPhase.Finished` okur.

**Demo kanal hedefi ve sonuç — #407 (D04).** Kod: `Media/DemoChannelGoal.cs`. Yalnız `Demo` profilinde geçerlidir; tam oyunun 10 milyon hedefi ve `ChannelResultRules` değişmez.
- **Puan:** Kusursuz (kalite 4) normal çekim 820.000, kusursuz boss çekimi 2.400.000 abonedir. Düşük kalite `kalite² / 16` ile çarpılır.
- **Sınır:** Bir konu bir kez, bir günde en çok 2 yayın sayılır (`CountedPerDay`). 2 değeri çalışma değeridir, kesin karar #411'dedir. `event_bioluminescence` normal konu sayılır.
- **Toplam:** Bu sınırlar içindeki en iyi geçerli toplam. Kesinleşmiş yayınlardan her seferinde baştan sayılır; dosyadaki `Followers` değerine güvenilmez. Bu yüzden tekrar yükleme çift abone üretmez ve fazladan yayın toplamı düşürmez.
- **Kayıt:** `PublicationSave.Quality` eklendi. Klip silinse de yayının puanı korunur. `MediaSaveData.DemoGoal` yalnız istemci aynası içindir.
- **Kredi:** Demo geliri eski formülle, takipçi sayısı 0 kabul edilerek hesaplanır; milyonlar ekonomiye karışmaz.
- **Sonuç:** Host `EconomyPlayerSync.DemoResultFollowers` alanını yalnız faz `Finished` iken yazar (öncesinde -1). 4.000.000 ve üzeri iyi son, altı kötü sondur. Bütün süreçler bu sayıyı gösterir, kendisi hesaplamaz.
- **Yeniden başla:** Yalnız host, yalnız bitmiş demoda. Önce boş birinci gün kaydı aynı doğrulamalı yazımla diske geçer (biten kampanya `.bak` olarak kalır), sonra oda kapanır. Yazılamazsa hiçbir şey değişmez. Ekip lobiden yeniden toplanır.

**Kayıt geri bildirimi — #404 (D06).** `RecordingFeedback` (Core) yalnız bilgidir; kalite ve ödeme kararını etkilemez. Host, `IRecordingFeedbackSource` üzerinden okur: süren çekimin durumu `NetworkPlayer.RecordingHint` ile yalnız çekene, biten çekimin kalitesi ve sebebi kayıt sonucu mesajıyla (`recording-result-v2`) gider. Değerler ağdan geçer: sona eklenir, araya girilmez. `FirstPublishGuide` ilk avdan ilk kesinleşen yayına kadar sıradaki adımı çoğaltılmış durumdan okur; ilerleme yazmaz, ödül vermez.

### İzlenebilir medya ve kanal — P4.2 taslak

Mehmet medya/oynatma, Utku hedef/kalite, Mert PC/arşiv/yayın/para/kayıt sahibidir. Encoding/kapsayıcı/paket seçimi teknik ön denemede netleşir; herhangi bir yöntem henüz doğrulanmış değildir.

1. Yakalama sadece oyuncunun kuşandığı oyun kamerası ve oyun ortam sesidir. Başlangıç bütçesi WORLD_SYSTEMS'te verilidir; kare/süre/boyut/limitler deneme sonucu belirlenir. Oyun dışı dosya, masaüstü veya mikrofon girdisi yoktur.
2. clipId ile recordingId ayrı ve bağlıdır. İstemcinin medya üretmesi doğrulanmış kalite/ödül hakkı vermez; hosttan gelen hedef/süre/kadraj sonucu ve güvenli dönüş gerekir. Boş kadraj veya ticari aday olmayan klip arşivde oynatılabilir, ödeme üretmez.
3. Medya manifest'i beklenen byte boyutu/hash/süre ile tamamlanır; yarım aktarım hazır değildir. Bütünlük denetimi görsel hileye karşı tam güvence iddiası değildir; oyun arkadaş co-op host güven sınırını korur. Aktarım kayıt/oyun hareketini boğmayacak şekilde sınırlandırılır ve gerçek ağda ölçülür.
4. PC kontrolü yakın oyuncuya verilir; diğerleri aynı aktif klip ve zaman konumunu izler. Kontrol sahibi ayrılınca kilit bırakılır. İstemcinin dosya yolu ödül veya arşiv yetkisi değildir; medya kampanya/clipId ile çözülür.
5. Yayın, gerçek PC yakınlığı ve güvenli/tamamlanmış medya ile uygundur. Ticari hak anahtarı campaignId/diveId/subjectId için tek en iyi adaydır; NPC veya Kanal seçimi hak kullanımıyla aynı işlemde kaydolur. Metadata yeniden adlandırma yeni hak yaratmaz.
6. Gün N'de onaylanmış publicationId sonucu N+1 sabahında bir kez ödenir. İzlenme/takipçi/gelir hostun sabitlenmiş kalite/yenilik/risk kurallarından gelir. İstemci veya video dosyası takipçi/para bildiremez.
7. P3 eski puan kayıtları izlenebilir medya gibi gösterilmez; uygun eski kayıt NPC yolunda bir kez ödenebilir. Silinen klibin yayın/ödeme geçmişi kalır; dosyayı silip yeniden ekleme tekrar kazandıramaz. Favoriler sessizce silinmez, dolu disk/yazma hatası görünürdür.
8. D06 korunur: kampanya ve ortak arşiv hostta kalır; başka host otomatik devralmaz. Yerel yeniden açma ve guest'e klip oynatma gerçek testtir; harici sosyal medyaya paylaşım bu API'nin işi değildir.

### Tekne satın alma ve aktif araç — P4.3 taslak

Mert limandaki fiyat/sahiplik/envanter/kayıt işlemini, Mehmet gövde/koltuk/hareketi, Utku rota uygunluğunu sağlar. Üç tanım (sandal/motorlu/araştırma) farklı gövde/kapasite/rota verisi taşır. Satın alma tekil vesselInstanceId üretir; eski araç silinmez. Aktif değişim sadece bütün oyuncular güvenli dönmüş, sefer yokken yapılır; sandık eşya aktarımı/koltuk temizleme/activeBoatId/kayıt atomiktir. Tekne sandığı denizde güvenli depo sayılmaz; batma veya araç satıp çoğaltma sistemi eklenmez.

**Uygulama (#109, `Core/P4VehicleContracts.cs`, `EconomyManager`).** Rapor: `docs/reports/P4-3-VEHICLE-SHOP.md`.
1. Kampanyada her araçtan tam bir tane vardır, bu yüzden `vesselInstanceId` = kararlı `boatId`: `boat-1` sandal (P3 kimliği korundu), `boat-2` motorlu tekne, `boat-3` küçük araştırma teknesi. Sandalın sahipliği P3 onarım durumundan türetilir (3 parça tamam = sahip), ayrıca saklanmaz; satılmaz, ikinci sandal oluşamaz.
2. Sıra sabit: motorlu tekne için sandal onarılmış, araştırma teknesi için motorlu tekne sahip olunmalı (`RequirementMissing`). Fiyatlar (900 / 2400) P4.5 denge turuna kadar **çalışma değeridir**. Ortak bakiye öder (D06: araç kampanya malı, kişisel envantere girmez); para eksiye düşmez; replay/çift istek tek çekim ve tek araç; yazma başarısızsa para ve sahiplik geri alınır.
3. Aktif araç tek kaynakta (`EconomyManager.ActiveVehicleId`, seam `ActiveVehicle.BoatId`): saklanan seçim hâlâ sahip olunansa o, değilse sandal, o da yoksa boş. Satın alma aktif aracı değiştirmez; değişim ayrı, limandaki satıcıda ve host'ta: sahip olunan, zaten aktif olmayan, sefer yokken (`TripActive`) ve koltuk boşken (`SeatsOccupied`) kabul edilir. Bu iki ret zamanla değişebildiği için istek kimliğine önbelleklenmez (DayClosing gibi).
4. Sefer otoritesi (`BoatTripManager`) yalnız aktif aracı bindirir/yürütür (`InvalidTarget` aksi hâlde); `BoatTripState.BoatId` aktif araçtır; harita simgesi yeni `activeBoatId`'ye bağlanır. Kayıtta sefer yine serialize edilmez: yeniden açılışta sefer `Docked` ve koltuklar boş, ama sahiplik ve aktif seçim korunur.
5. Kayıt şeması v6: `HasFleet`, `FleetPurchasedBoatIds` (yalnız satın alınanlar), `FleetActiveBoatId`. Eski dosya sandal dışında araç vermez; kurcalanmış dosya kuralların vermeyeceği aracı (zinciri eksik, bilinmeyen id, tekrar) veremez, sahip olunmayan aktif id sandala düşer. Rota açılımı ayrı bir liste değildir: Utku'nun rota tanımındaki gerekli tekne sınıfı (`VehicleClass`) ile **sahip olunan/aktif araçtan türetilir**; rota kimlikleri #108 ile gelince bağlanır.
6. Limanda dördüncü hizmet noktası: `VehicleVendor` / `vendor-vehicle` (`TownServiceCatalog.All` artık 4). Araçlar yalnız bu satıcıda, ekipman/tekne parçası yalnız ekipman dükkânında satılır (`NotAtShop`).
7. Ekipman kademeleri aynı katalogda (`EquipmentDefinition` slot/seviye, Mehmet'in `DiverEquipmentRules`'ı bunu çözer): `camera-basic`(1) → `camera-advanced`(2, 400) → `camera-professional`(3, 900), her kademe önceki kademeyi aynı oyuncunun yükünde ister; `fins-1`, `bag-1`, `harpoon-1` birer yükseltme. Satın alma sonucu yalnız satın alan oyuncunun yüküne gider. D06: yalnız host'un yükü kayda yazılır (tüp/kamerayla aynı).
8. Kapsam dışı (bilinçli): tekne sandığı/sandık eşya aktarımı (taslaktaki `sandık` alanı bu issue'da yok), tekne satışı, yakıt/bakım. Mehmet'in `NetworkBoatController`'ı bugün yalnız `boat-1`'i hareket ettirir; `boat-2/3` seçilebilir ve sefer otoritesi onu bindirir, ama fiziksel gövde/hareket #107'dedir.

### Boss, görev ve araştırma — P4.4 / P4.5 taslak

Utku hostta boss hedef/evre/sağlık ve tek encounterId; Mehmet hasar/oyuncu/ekipman; Mert görev/ödül/kayıt sahibidir. Araştırma ve av sonucu aynı ana görev ödülünü ikinci kez oluşturamaz. Boss sonucu güvenli dönüş checkpoint'ine bağlanır; tamamlanmamış dalışın sonucu host ayrılmasında geriye dönebilir. Normal avcı türü gerçek boss davranışının yerine geçmez; üç okunur saldırı/zayıf nokta ve solo–dört oyuncu kontrolü gerekir.

**Uygulama (#123, `Core/P4ProgressionContracts.cs`, `Progression/DeepProgressionAuthority`).** Rapor: `docs/reports/P4-4-DEEP-PROGRESSION.md`.
1. Zincir tek kaynakta, host'ta, **sırası atlanamaz**: Encyclopedia → Rumor → Trace → Discovery (= boss açık). Encyclopedia ve Rumor **türetilir**, ikinci keşif kaydı yoktur: ilk host-sayılmış tür gözlemi ansiklopediyi, ardından keşfedilmiş ilk **Reef** hücresi söylentiyi açar (gözlem kimliği / hücre kimliği kanıt kimliği olur). Trace ve Discovery'yi yalnız **host tarafındaki world katmanı** besler.
2. Kanıt beslemesi: `DeepProgressionEvidence.TrySubmitTrace(player, traceId, cellId, depthBandId, requestId)` ve `TrySubmitDiscovery(player, arenaId, cellId, depthBandId, requestId)` (host seam'i, RPC yok: guest bir iz/keşif bildiremez). Hücre ve bant host'un oyuncuyu **gerçekten** gördüğü değerlerdir. Utku `IDeepProgressionWorld`'ü (`IsValidTrace`, `IsDiscoveryArea`) `DeepProgressionWorld.Bind` ile bağlar; **bağlı değilken hiçbir iz/keşif kabul edilmez (fail-closed)**. Gereken iz sayısı `DeepProgressionIds.RequiredTraceCount` = 3 (**çalışma değeri**): Utku en az bu kadar farklı iz noktası tanımlamalı, kimlikler serbest. Aynı iz kimliği (kim bildirirse bildirsin) bir kez sayılır.
3. Mehmet için okuma modeli: `BossProgression.IsAvailable(DeepProgressionIds.BossId)` ("boss-deep-1") yalnız tamamlanmış keşiften sonra true; bağlı değilken Locked. Encounter bitince `DeepProgressionEvidence.TryCompleteBoss(bossId, encounterId, requestId)` ile **bir kez** kaydedilir (ikinci encounterId ikinci tamamlama değildir). Aktif/sağlık/içerideki oyuncular gibi geçici encounter durumu **kalıcılaştırılmaz**.
4. Kayıt şeması v7: `HasProgression` + `DeepProgressionSaveData` (sürüm, aşama, kanıt kimlikleri, iz kimlikleri, tamamlanan boss'lar), aynı kampanya dosyasında, geç bağlanan otorite (gün/keşif/medyayla aynı kural). Eski dosya = kapalı varsayılan. Geri yükleme **aşama sayısına güvenmez**: her aşama kanıt kimlikleriyle desteklenmeli, desteklenmeyen kısım en yüksek tutarlı aşamaya düşer (tutarsız/kurcalanmış kayıt boss açamaz; bilinmeyen sürüm = kapalı; sahte boss kimliği/açılmamış tamamlanma atılır).
5. Ağ/UI: aşama ve iz sayısı her oyuncuya aynalanır (`EconomyPlayerSync`), ansiklopedide (J) tek satır gösterilir; **konum, iz/arena kimliği veya boss bilgisi taşımaz**, yalnız bir sonraki eylemin türünü söyler.

**Uygulama (#132, `Core/P4LivingContracts.cs`, `Living/LivingWorldAuthority`).** Rapor: `docs/reports/P4-5-LIVING-WORLD.md`.
1. Günün hedefleri: **bir balık siparişi + bir video sponsoru** (3 + 3 şablon, ayrıca uyuyan `sponsor-night`). Seçim `(gün, gün tohumu, uygun şablonlar)` fonksiyonudur; yüklemede yeniden zar atılmaz. Ürün yolunda `IOrderTargetWorld.CanOffer` yüklenmiş gerçek tür/olay tanımlarını, habitatı, kayıtlı tekne sahipliğini, resif keşfini ve gün/seed'den hava uygunluğunu `P45WorldObjectiveEligibility` üzerinden tüketir. Kıyı habitatına teknesiz ücretsiz erişim korunur; resif motorlu/araştırma, derin araştırma + resif keşfi + sakin hava ister. Bilinmeyen tür/habitat kabul edilmez; canlı koordinatı dışarı verilmez. `IOrderWorld` eski dar sağlayıcılar için korunur. Gece sponsoru kayıt anının doğrulanmış gece kanıtı bulunmadığından üç etkin şablon bütçesine eklenmez; uyuyan kayıt olarak kalır.
2. İlerleme yalnız host olaylarından: `EconomyManager.OnCatchesSold` (ayarlanmış+kaydedilmiş balık teslimi, teslim kimliği tekil) ve `ChannelAuthority.OnPublished` (kabul edilip yazılmış yayın + doğrulanmış manifest). Kanıt kimliği bir kez sayılır; ödül kimliği (`reward:dayN:<şablon>`) `EconomyManager`'da da (`RewardIds`, şema v8) saklanır: tek ödeme. Ödül + kayıt tek yazımda; hata → ikisi de geri.
3. Gelişim (`home-2`, `town-fisher`, `town-shop`, `town-dock`): tek seferlik, ortak bakiyeden. Etkiler `DevelopmentEffects` seam'inden okunur (depo +20 yuva, av satışı +%10, `tube-3` stoğu, araç −%15); bağlı değilken taban değerler.
4. Roller: tip/etki **Mehmet'in** (`CrewRole`, `CrewRoleEffectBinding.TryApplyRoleServer`, #130). Burada serbest seçim (PC, dalış dışı) + kayıt (yalnız host rolü, D06) + yoklamalı uzlaştırma; bonus tabandan yeniden hesaplandığı için katlanmaz.
5. Kayıt şeması v8: `HasLiving` + `LivingWorldSaveData` (tahta, kanıt kimlikleri, gelişimler, host rolü) + `RewardIds`; fail-closed geri yükleme (bilinmeyen/yanlış tür şablon, aralık dışı ilerleme, tekrarlı gelişim, geçersiz rol, bilinmeyen sürüm).

Sponsor/sipariş, keşif/ödeme/rol/geliştirme olaylarını kimlikleriyle tüketir; erişilmeyen hedefi görev olarak üretmez. Rol bonusları loadout gibi temel değerden yeniden hesaplanır; ücretsiz rol değişimi bonus katlamaz. Gün/kanal/tekne/ansiklopedi/boss/ev için şema göçü, eski kaydı geri yükleme ve tekrarlı sonuç testi ilgili ara teslimin işidir.

## 14 Ekim 2026 — kıyıda parça toplama (#157)

`NetworkPlayer.HandlePickup` gerçek host raycast/mesafe/görüş doğrulamasından sonra hedef türünü ayırır. Ücretsiz sandal parçası bağlı, etkin oyuncu için Prep/Dive/Return sırasında fiziksel E etkileşimiyle alınabilir; balık/catch toplama yalnız aktif dalışta kalır. Offline oturum, sahne yükleme, pasif oyuncu ve `DayLock.IsLocked` iki yolu da `InvalidState` ile reddeder. Parça kimliği, request replay, tek contribution, ekonomi/save ve kayıtta 2/3 devam davranışı değişmez. UI notu artık kıyıda E toplamasını açıklar.

Bu teslim fiziksel taşıma/keser/çivi sistemini uygulamaz; mevcut found-part yolu hâlâ doğrudan katkıdır. Yeni fiziksel tamirin edinme/contribution ayrımı ayrıca planlanır. Yerel iki süreçli test, ayrı bilgisayar veya bütün #157 kabulü değildir.

## 15 Ekim 2026 — kesintisiz dünya oturumu (#157)

`PrepArea` yalnız çevrimdışı/oda giriş sahnesidir. İlk `Lobby → Prep` dünyaya girer; bundan sonra `Prep`, `Dive`, `Return` ve yeniden `Lobby` aynı `DiveTestArea` içinde kalır. `CompleteReturn` eve taşımaz ve sahneyi yeniden yüklemez. Ev/PC/depo için fiziksel yol yürünür. Faz geçişinde mevcut konum korunur; ilk dünya girişi ve D07 yeni-gün sabah yerleşimi bunun dışında açık yerleşim sınırlarıdır.

Network katmanı world assembly'sine bağımlı olmaz: oturumun `SpawnPoseProvider` bağını Composition sağlar. Dünya içinde dört `WorldAnchorIds.HomeSpawn` anchor'ı kullanılır; eksik/çift anchor deniz başlangıcına düşmez. Network lab bağ yokken yazılı `PlayerSpawnPoint` kullanır. Sabah yerleşimi client id sırasına değil `AdmissionPolicy` slotuna göre yapılır; bütün hedefler çözülmeden kısmi yerleşim yapılmaz. Evdeki iki kuzey spawn'ın z'si `0.5 → -0.25` alınır; yataktan kalkış ile kapsül çakışması engellenir. Ağ uyumluluk token'ı `DeepDive-P4-1` olur; aynı oturumdaki build'ler eşleşmelidir.

6 Aralık P4.10 ev girişi: `HomeSceneSetup` ön cephe fizik parçalarını mevcut `HomeDoor` noktasında kurar. Ortadaki 4,60 m açıklığın kapısı, yaşayan oturumdaki oyuncu konumlarından yaklaşmayı takip eder. Kapalı kapı merkezi geçişi fiziksel olarak kapatır. Yaklaşma açılmayı başlatınca geçiş kullanılabilir. Son oyuncudan sonra kapanır. İstemciler aynı yayımlanmış oyuncu konumlarını kullanır; kapı durumu için RPC ve kayıt alanı yoktur.

`ContinuousWorldSmokeDriver` ve `tools/Test-P46-ContinuousWorld.ps1` yalnız development build'de açık komutla kurulur. Ürün spawn sağlayıcısı değiştirilmez, test oyuncusu teleport edilmez; hareket RPC'si, F hizmet isteği, fiziksel H/yatak isteği ve gerçek erken-uyku özeti kullanılır. Eski P1/P3 alt sistem smoke'ları deniz fixture yerleşimini açıkça loglar ve dünya turu kanıtı sayılmaz. Bu teslim yeni sanat, beş tür, fiziksel keser/çivi tamiri veya ayrı bilgisayar/üç gün kabulü değildir.

## Ortak red sonuçları

En az şu nedenler ayrıştırılmalıdır: `WrongPhase`, `InvalidTarget`, `OutOfRange`, `NotVisible`, `InventoryFull`, `AlreadyClaimed`, `AlreadyProcessed`, `InsufficientFunds`, `PlayerInactive`, `SaveFailed`, `SessionClosed`.

Plan 3.0'da gerekirse `WrongService`, `BoatNotRepaired`, `SeatOccupied`, `TripInProgress`, `DiversStillOutside`, `RouteLocked`, `DayClosing`, `MediaNotReady`, `ArchiveFull`, `PublicationAlreadyQueued`, `RightsConsumed`, `VesselInUse` ayrıştırılır. İsimler uygulamadan önce netleşir; UI bekleme/red nedenini açıklar.

Bu isimler ilgili fazın API tasarımında kesinleştirilir. Red, durum değişikliği yapmadan anlaşılır UI geri bildirimi üretmelidir. Ağ tekrarı gibi AlreadyProcessed sonucu varsa daha önceki sonuç döndürülebilir.

## Sözleşme değişikliği

1. Değişiklik gerekçesi ve etkilenen üretici/tüketiciler yazılır.
2. Etkilenen kişiler değişikliği inceler; kapsam büyüyorsa plan değişikliği süreci uygulanır.
3. Test sağlayıcıları, gerçek uygulamalar, kayıt/ağ uyumluluğu ve bu belge birlikte güncellenir.
4. Birleştirme dalında derleme ve ilgili regresyon geçmeden sözleşme tamamlanmış sayılmaz.

## Hangi ayrıntı ne zaman kesinleşir?

| Zaman | Birlikte netleştirilecek konu |
|---|---|
| P0 | Oyuncu kimliği, oturum aşaması, sahne geçişi ve P1'de gereken temel sınırlar |
| P2 başlamadan | Av/toplama/çanta API'si, kapasite reddi, güvenli dönüş ve pasif/kopan oyuncunun avı |
| P3 başlamadan | Çekim değerlendirmesi, tekrar ödül, ortak para, ekipman tahsisi, kayıt/yedek/disk hatası |
| P3.1 öncesi (revizyon) | İnsan sunum durumları, el/uzak gövde, rig ve ekipman model/poz eşlemesi — Mehmet/Mert, su durumunda Utku |
| P3.2 öncesi (revizyon) | NPC mesafe/işlem, otomatik ödemeden teslim adayına dönüşüm, çanta/emanet ve şema göçü — üç alan sahibi |
| P3.3 öncesi (revizyon) | Onarım parça otoritesi, sefer/koltuk/rota, erken dönüş/kopma — Mehmet/Utku/Mert |
| P4.1 öncesi | DayState/DiveState ayrımı, uyku/00:00, güvenli yük, harita/keşif ve günlük kayıt işlemi |
| P4.2 öncesi | Gerçek klip teknik ön denemesi, medya manifest/aktarım/oynatma, NPC veya kanal tek hak ve günlük ödeme |
| P4.3 öncesi | Üç tekne sahipliği/aktif değişim/sandık, üst kamera yetenekleri ve rota/harita verisi |
| P4.4/5 öncesi | Boss/araştırma/ödül, ansiklopedi kanıtları, uygun sipariş/sponsor ve rol/geliştirme verileri |

Bağlantının iki tarafını yazacak kişiler kısa bir görüşmede alanları ve örnek sonucu netleştirir. Ayrı imza matrisi gerekmez; değişiklik bu belgeye ve ilgili göreve yazılır. Hiç kimse diğer tarafın beklediği veri tipini sessizce değiştirmez.

P2 başlangıcı: Mehmet, Utku ve Mert av/vuruş/çanta istek ve sonuçlarını bağımlı koddan önce netleştirir. Bu açılış kaydı sözleşme uzlaşısı değildir.

## P4.8 / #186 — Fiziksel tamir sözleşmesi önerisi

### 29 Ekim #161 — Kabul edilmiş eylemin kozmetik sunumu

Kullanıcı Mehmet'in kalan işlerini ve ek görsel ayrıntıları uygulamayı istedi. `CatchObject.CollectedForPresentation` yalnız çanta kabulünden sonra ilk tüketimde oyuncu/tür/kaynak bildirir; `EconomyPlayerSync.ServiceOutcomeForPresentation` gerçek servis sonucu yazıldıktan sonra bildirim verir. Eski `Claimed` imzası, çanta/ödeme/save yetkisi değişmez. Composition yalnız kabul edilmiş, pozitif adetli FishBuyer sonucunu sunar. Aynı servis request'i ikinci kasa üretmez.

İsteğe bağlı `DeepDive.P49.VisualAction.v1` named message host→bağlı oyuncular içindir: player NetworkObjectId, monoton sequence, server time, Collect/Deliver türü, world source, FixedString64 tür kimliği, adet. Alıcı yalnız server göndereni, geçerli boyut/sonlu koordinat/zaman/adet, mevcut player nesnesi ve yeni sequence kabul eder; 1.8 saniyeden eski eylem oynatılmaz. Bu mesaj bir istek değildir, gameplay yazarı yoktur. Yeni NetworkVariable/RPC düzeni veya kayıt alanı eklenmediğinden mevcut DeepDive-P4-5 el sıkışması korunur; eski oyuncu bu isteğe bağlı görsel uzantıyı göstermez. Yeni görsellerin iki tarafta görünmesi için aynı yeni build gerekir.

Tekne sunumu mevcut `BoatTripPlayerSync.MySeatId` aynasından sürülür; ilk spawn/late join oturmuşsa eski binme animasyonu tekrarlanmaz. Yatakta kullanılan genel `Seated` tek başına tekne pozu başlatmaz. Tekne oturuşunda beden ve göz -0.52 m görsel offset alır; root/koltuk/rota değişmez ve etkileşim ışını aynı gerçek göz noktasını kullanır. Eldeki torba/kasa ve kabul edilmiş av kopyası collider/NetworkObject taşımaz. Kayıt, tamir, pasiflik veya ekipman değişimi görsel toparlanmayı keser; giriş/hareket/ekonomi animasyonu beklemez. Ses ve son insan/ayrı PC kabulü #164'te kalır.

1 Kasım #220: kalıcı torba gerçek pozlanmış kalça kemiğine metre cinsinden bağlanır; oturuşta bankonun önünde asılır. Görsel askı ve birinci/üçüncü şahıs avuç IK'sı aynı pozlanmış beden çerçevesini tüketir. Faz değişimi ve disable/despawn eski eşyayı ve binme toparlanmasını temizler. Mesaj/şema/otorite sınırları yukarıdakiyle aynıdır; kalça/IK ölçümü gameplay konum yazarı değildir.

[Somut öneri ve sekiz eski kayıt geçişi](P48_REPAIR_CONTRACT_PROPOSAL.md), mevcut pickup/purchase katkısından edinme–taşıma–son darbe ayrımına geçişi açıklar. R01/R02/R11 kesinleşmiş karar veya uygulanmış ürün API'si değildir. `BoatPartClaim`, `TryContributeBoatPart`, v8 kayıt ve mevcut üç teknik ID bu hazırlıkla değiştirilmez. #187 Mehmet, #188 Utku ve #189 Mert aynı dar sözleşmeyi tüketir; #141/#159 başlama ve gerçek ekip kabulü sınırları korunur.

### 18 Ekim #187 dar kullanıcı istisnası

24 Ekim #187 sunum bağlantısı: `DiverPresentationCatalog` isteğe bağlı `repairPlankPrefab` (`Grip_Left`/`Grip_Right`), `repairHatchetPrefab` (`GripPoint`) ve `repairImpactClip` tüketir. Grip işaretleri yalnız mevcut el kemiklerini yönlendirir; root-motion, RPC veya ekonomik katkı üretmez. Atanmamış nihai kit mevcut prototipe düşer; #189 sanat/alet teması kabulü oluşmaz. `-p187-purchase` ve `-p187-video` yalnız açık development senaryosudur; normal oyuncuya disk hatası sağlayıcısı kurulmaz.

Kullanıcı #141/#159 açık kalırken #187 uygulamasını açıkça yetkilendirdi. Yukarıdaki hazırlık notunun ardından edinme/son darbe ayrımı uygulanır: v9 UnusedBoatPartIds yalnız edinilmiş ve kullanılmamış üç stable ID'yi tutar; BoatPartIds tamamlanmış katkıdır. Bir ID iki listede birden olamaz. v1-v8 tamamlanmış bitleri korunur, kullanılmamış malzeme verilmez. Son darbe kullanılmamış ID'yi çıkarıp tamamlanmışa ekler ve tek save yazar; save reddinde ikisi/revision geri alınır. Taşıyıcı/yuva rezervasyonu ve yarım darbe geçicidir. Kopma/pasiflik/gün kapanışı malzemeyi ortak askıya döndürür. Ağ değişkeni düzeni değiştiği için protokol DeepDive-P4-5; eski build kabul edilmez. #188/#189 ve gerçek ekip kabulü ayrıca kalır.

# Güncel durum ve görev takibi

2 Aralık kullanıcı kararı: Dört kişilik ortak kampanya, öndeki koltuktan elle tekne sürüşü, seçilen güvenli noktada çapa, tekneden dalış, av ve elle limana dönüş, kazanılan parayla kafa kamerası alıp avlanırken kayıt. [Sürüş #360](https://github.com/mehmetalisahingm/DeepDiveGame/issues/360), [çapa/dalış #361](https://github.com/mehmetalisahingm/DeepDiveGame/issues/361), [kafa kamerası #362](https://github.com/mehmetalisahingm/DeepDiveGame/issues/362), [dört kişilik kampanya #363](https://github.com/mehmetalisahingm/DeepDiveGame/issues/363).

7 Aralık yerel #360 teslimi: Normal açılışta ön koltuk elle sürüşü alır. Host su ve iskele açıklığını doğrular. Harita limanı, üç dalış noktasını ve teknenin host konumunu gösterir. 1.827 EditMode testi ve Windows derlemesi geçti. Dört yerel süreçte tamir edilmiş sandala binme, üç farklı noktaya seyir, elle yanaşma ve kuru iskeleye inme doğrulandı. Ayrı koşuda gerçek sürücü bağlantısı kesildi, tekne durdu ve kalan üç süreç dümenin hosta geçtiğini gördü. Ekibin nihai kabulü [#164](https://github.com/mehmetalisahingm/DeepDiveGame/issues/164) kapsamında sürer.

4 Kasım kullanıcı kararı: Ortak kanalın ana hedefi 10.000.000 abone; gerçek av/çekim, balık büyüklüğü ve kamera seviyesi oynanabilir döngüye bağlanır. [10M döngü hedefi](CHANNEL_GOAL_10M.md), #252–#255. Bu hedef kaydı tamamlanmış özellik veya tarih taahhüdü değildir.

4 Kasım kullanıcı, [şehir–mağaza–deniz konseptinin](VISUAL_TARGET_20261104.md) genel görsel yönünü onayladı. Konsept yapay zekâ ile üretilmiştir; mevcut oyun veya kesin teslim tarihi değildir. Sahilin şehirden anlamlı uzak olması ve birinci kişi/oyun sözleşmeleri korunur.

4 Kasım kullanıcı önceliği: Teslimler oyuncunun tek sürümde hissedeceği büyük ve bütünlüklü gelişmeler olarak değerlendirilir. Şehir örneği #162: ev–dolu sokak–girilebilir mağaza–raf/sepet/kasa–sahil; deniz örneği #163: su–habitat–ayırt edilir balık–av/çekim ve dönüş. #249/#250/#172 gibi görevler alanlara göre yürütülür; tek alt görevin kapanışı ortak deneyimin bittiği anlamına gelmez. Bunlar henüz uygulanmış sonuç değildir.

4 Kasım kullanıcı ürün kararı: P4.10’da dükkânlar sahilden anlamlı uzak şehir bölgesindeki gerçek binaların girilebilir zemin katlarıdır. İlk örnek ekipman mağazası; açık giriş, dolu raf, esnaf ve içeride ayrı kasada ödeme, kesintisiz ev–şehir–sahil yürüyüşüyle tamamlanır. #153/#162 güncellendi. Bu kapsam/öncelik kaydıdır; dünya veya bina uygulanmış değildir. Oyuncuya görünen işlerde görüntü ve gerçekçilik geliştirilip gerçek oyun kanıtıyla değerlendirilir. P4.12/#164 son kabulü korunur.

Plan **3.2 — 25 Ekim 2026**. Temel içerik bütçesi korunur; eski ara-kabuller son gelişmiş sürüme ertelendi.

3 Kasım devamı: #242 `7be9ec8` ile entegrasyona birleşti, #241 kapalı. #245 kullanılmayan test Docker imajını Windows build öncesi boşaltma koruması kendi Unity/Windows CI SUCCESS sonrası `28bdeae` ile birleşti; #243'teki eski disk/exit125 FAIL'leri korunur. Mehmet #246 seçilen ürünü iki elde sepette taşıma sunumunu uyguluyor: ilk gerçek rig testi 3.2 cm erişim açığını yakaladı, eşik gevşetilmeden tutuş yüksekliği düzeltildi; 3/3 odaklı ve 1486/1486 tam EditMode PASS. Windows/iki kamera runtime kanıtı ve CI henüz bu notla verilmez. Tam şehir/iç mekân, #164 ve #207 açık kalır.

3 Kasım: #239 göz ışını düzeltmesi (989f05f) ve #240 beş tür runtime gözlem paketi (b7da1c) yeşil PR kontrolleriyle entegrasyona birleşti. #220 Mehmet el/torba/eylem üretim işi, kaynakları ayrılmış runtime kanıtı ve #233 son CI kontrolüyle kapatıldı; #161/#164 ve #207 açık kalır. Yeni #241 raf seçimi ve kasada ayrı ödeme oyuncu bağlantısı PR #242'de: ilk kaynakta 1482/1482 EditMode, iki gerçek GPU seçim/iptal/tek ödeme/tam gün/fresh-host reload; son katalog eşlemesinde 4/4 odaklı test ve Windows build PASS. Kaynakları ayrılmış [rapor](../reports/P410-SHOP-241-20261103.md). CI/merge #242'de izlenir; tam şehir/dükkân içi ve elde ürün taşıma teslimi değildir.

3 Kasım Utku / #219: doğal zemin, 38 parçalı resif ve fiziksiz balık sınırı PR'da; #218 R05 evleri uygulandı, #236 kum katmanı arazi yüzünden kaldırıldı. **1494/1494 EditMode; yerel Windows build'de ürün günü, dünya turu ve beş tür av/satış/görüş koşusu 1/2/4 süreç PASS, boss 1 FAIL + 3 PASS (istemci `walk` kanıtı, nedeni kanıtlanmadı).** Kare süresinde yeni ve eski zemin arasında ölçülebilir fark yok (yalnız gündüz, sabit bakış). Ayrı PC, insan, gece ve görsel kabul açık; görsel kusurlar [raporda](../reports/P411-SEABED-20261103.md). #219/#155/#163/#164 kapanışı değildir.

1 Kasım Mehmet üretim kapanışı: **#187 fiziksel tamir uygulaması teknik olarak kapandı; #220 el/torba temel sunumu #224 ile birleşti**. #224 son başı `5cba8a3` Unity/Windows, ürün günü ve 1/2/4 dünya CI PASS sonrası `b4d1ebb` olarak entegrasyona birleşti. Aynı birleşmiş Windows build'inde dört GPU dünya/yatak/reload, solo ve iki GPU eylem/tam ürün günü/gerçek klip/reload, dört süreç tamir yarışı/iptal/gerçek kopma-rejoin/00:00/reload ve iki GPU kazanılmış satın alma/gerçek disk reddi/retry/iki bakış tamir videosu/reload PASS. Yerel birleşik üretim kaynağında 1444/1444 EditMode PASS. [Kaynak ve ham sonuçları ayrılmış kapanış](../reports/P49-CONTACT-220-20261101.md#birleşmiş-windows-kaynağında-son-teslim--b4d1ebb). Balık kopyasının görünürlüğünü ayrıca zorunlu kılan #229, gerçek donmuş mesh merkezi ve daha okunur elde taşıma pozu ekler: 1447/1447 ilk, güncel tür/resif kaynaklarıyla 1453/1453 birleşik EditMode ve Windows build PASS; ilk iki GPU görünür balık/tam döngü/reload PASS. Son 1/2/4 tekrarları ve CI/kapanış #229/#220'de izlenir. Bu yalnız Mehmet'in üretimidir; #161/#160 üst işi, #188/#189 alan kabulleri, #207 eski sıçrama kök nedeni ve #164 insan/ayrı PC/üç gün/son grafik kabulü açık kalır. Faz veya başka kişi adına onay verilmez. `b4d1ebb` entegrasyon push CI koşuları sonraki işler nedeniyle cancelled; PASS diye sayılmadı, yukarıdaki PR ve yerel birleşmiş build kanıtı ayrı tutulur.

1 Kasım Mehmet: #216, son başın Unity/Windows, ürün günü ve 1/2/4 dünya CI kontrolleri PASS sonrası `a7adc55` ile entegrasyona birleşti; aynı kod/build ağacında iki süreç ürün günü ve fresh-host reload tekrar PASS. Devam işi **#220 / PR #224** gerçek kalça pozuna bağlı torba/askı, iki rigde ortak omuz çerçevesi ve ölçülen avuç teması getirir. İlk `9eac945` iki GPU tam döngü/video/temas/reload PASS; görüntü sonrası banko önü torba düzeltmesi `4ec952b` **1413/1413 EditMode ve Windows build PASS**. Son 1/2/4 tekrarları ve CI/merge #224'te izlenir; [kaynakları ayrılmış rapor](../reports/P49-CONTACT-220-20261101.md). #161/#187 üst işi, #207 tarihsel kök neden ve #164 insan/ayrı PC/üç gün kabulü bu notla kapanmaz.

30 Ekim Mehmet / P4.9 devamı: #216'da avın torbaya konması, kayıtlı satışın kasa teslimi, sandal bankoları ve koltuk beden/göz sunumu üretildi. Son oyun/varlık kodu `47e616e` iki gerçek GPU sürecinde tam ürün günü/gerçek klip/sefer/reload ve iki bakıştan görünür eylem kanıtı verdi. Development tamir yürüyüşü `513d2f7`: **1407/1407 EditMode, dört gerçek GPU sürecinde parça yarışı/iptal/kopma/rejoin/00:00 ve fresh-host reload PASS**. CI'daki ayrı iki oyunculu av yaklaşımı FAIL'i korunur; `2e4c890` yalnız test sürücüsünün sığlık burnunu geçerek alçalmasını geneller. Son `2e4c890` normal iki süreçli üç dalış/av/satış/gerçek klip/sefer/uyku ve fresh-host reload PASS; CI/merge #216'da izlenir. Bu faz veya #207 kapanışı değildir. Kaynak, üç ayrı binary manifesti ve özgün FAIL'ler [eylem raporundadır](../reports/P49-PLAYER-ACTIONS-20261029.md).

30 Ekim kullanıcı talebiyle yeni somut alt işler açılıp atandı: **#220 Mehmet** el teması/bedene bağlı torba/eylem geçişleri; **#219 Utku** doğal taban ve mercanlı habitat; **#217 Mert** mercan/kaya/bitki kiti ve **#218 Mert** eksik iki balık/ayırt edilir tür seti. Bunlar #161/#163/#155'in üretim alt işleridir; üst işleri veya #164 nihai kabulünü kapatmaz. Utku taban/yol işini şimdi ilerletebilir, nihai set #217/#218'i tüketir. Şehir #153/#162, P5/P6 kilidi ve D06 korunur.

29 Ekim su paketi devamı: #213'ün `afddb1d` başında Unity/Windows ve ürün günü CI PASS; dünya CI 1/2 PASS, dört oyuncu yatak/gün sonu step 8 FAIL. `1a92e0c` yalnız development dünya sürücüsünün yatak yaklaşmasını güney koridoruna alır, son toleransı sıkılaştırır ve host ret/ışın tanısını kaydeder; oyun etkileşim/uyku otoritesi ve süre/hareket sınırları değişmez. Yeni Windows build'de dört gerçek GPU süreci + fresh-host reload PASS; kaynak, orijinal CI FAIL ve yeni JSON'lar [raporun 29 Ekim ekindedir](../reports/P411-OCEAN-20261026.md#29-ekim--dört-oyunculu-ci-devamı). Son başın CI/merge durumu #213'te izlenir. Bu test sürücüsü düzeltmesi #164 insan kabulü veya #207 kusur kapanışı değildir.

26 Ekim kullanıcı ataması / Q07–Q08: su görselleri tek uygulayıcı olarak Mehmet'e devredildi. Hareketli ufuk suyu, Fresnel/gerçek düzlemsel yansıma, derinlik kırılması/soğurması, kıyı köpüğü ve su izi, gün/gece gökyüzü, su çizgisi, taban ışığı/parçacık ve yumuşak yüzey/kıyı göz geçişi uygulandı. **1377/1377 EditMode, Windows build; iki gerçek GPU sürecinde yüzey–sığ–resif–derin–yüzey videosu + üç dalışlı ürün günü/gerçek clip/sefer/reload; son göz düzeltmesiyle iki GPU'lu dünya turu/reload PASS**. Kaynaklar, SHA256, gerçek videolar ve korunmuş gözlemci-bekleme FAIL koşusu [su raporundadır](../reports/P411-OCEAN-20261026.md). #163'ün habitat/tür/değer/boss ve ses işleri ile #164 son kabulü açıktır; bu paket doğal deniz tabanı geometrisini tamamlamaz. Eski #207 kusuru kapanmaz. Önceki P4.8 önceliğine bu dar kullanıcı su ataması eklenmiştir.

26 Ekim Mehmet / P4.9 9-2: kamera/zıpkın için kısa indir–değiştir–kaldır geçişi, ara pozdan geri seçim ve kamera kademesi geçişi uygulandı. Yerel eller/prop ve uzak beden aynı host ekipman aynasından sürülür; kayıt/tamir önceliği ve hareket otoritesi korunur. **1368/1368 EditMode, Windows build, iki gerçek süreçte kuşanma/geri seçim/sahipsiz kamera reddi ve üç dalışlı tam ürün günü + fresh-host reload PASS**. Gerçek iki bakış videosu ve binary hashleri [rapordadır](../reports/P49-EQUIPMENT-TRANSITIONS-20261026.md). #161 tüm eylemler/9-3/9-4 ve nihai kabul açık kalır. #209 CI sonrası `2b40743` olarak entegrasyona birleşmiştir; eski #207 hareket vakası çözülmüş sayılmaz.

Aktif faz: **P4 üretim**; öncelik **P4.8 tamir/görsel kit**, P4.7'den taşınan kit ve yerleşim işleriyle birlikte. P0–P3 kapalı; P4.5 birleşti. Kullanıcının 25 Ekim açık talimatıyla P4.6/P4.7 eski ara-kabul bekleyişleri **ertelenerek idari kapalıdır**. #138/#140/#141/#156/#157/#159/#173 son kontrolleri [P4.12/#164 erteleme defterine](DEFERRED_ACCEPTANCE.md) taşınır; PASS veya bitmiş grafik kaydı değildir. P4.7–P4.11 mevcut üretimi eski ortak kabulü beklemez; gerçek kod/varlık girdileriyle küçük paketler ilerler. P5/P6, P4.12 ve P4 main/build kapanışını bekler.

Bilinen özel tamir tekrarı hatası **#207** açık kusurudur. #206, son başında Unity/Windows, ürün günü ve 1/2/4 süreç dünya CI kontrolleri geçtikten sonra `43e150d` ile `codex/p4-integration` dalına birleşmiştir; bu faz kapanışı değildir. #171/#172 ve #187/#188/#189 dâhil kalan sanat/yerleşim/etkileşim işleri açık kalır. Aşağıdaki tarihli eski “kabul açık/sonraki aşama kilitli” notları tarihsel kanıttır; güncel çalışma sırası bu paragraf ve erteleme defteridir.

25 Ekim #207 raporlama paketi: ilk süreç hatasında diğer oyuncular kendi FAIL raporlarını yazar; çökme/eksik JSON açıkça runner kaynaklı FAIL üretir. Yanlış eşzamanlı koşu kilitlenir; zaman/konum örnekleri saklanır, gerçek rejoin sonrası ev yerleşiminden itibaren hareket denetimi tekrar açılır. 1,5 m sınırı korunur. 10/10 runner regresyonu, Windows build, dört gerçek süreçte race/kopma/rejoin/00:00 ve fresh-host reload PASS. İki süreç satın alma ve kasıtlı hata kanıtı [rapordadır](../reports/P48-QA-207-20261025.md). Eski 1,535 m vaka yeniden üretilmediği için #207 kapatılmaz; bu paket onun kök nedenini kanıtlamaz.

25 Ekim yeni Mehmet teslimi: `40eb065` kaynağında özgün meşe tahta/deri sargılı çelik keser/çivi/onarım paneli ve vuruş sesi kataloğa bağlandı. Yerel/uzak avuç tutuşu, parmak kapanması ve host darbesiyle çiviye temas/oturma eklendi. **1357/1357 EditMode, Windows build, iki gerçek süreçte kazanılmış satın alma/taşıma/iptal/üç darbe/gerçek disk reddi/retry ve yeni host reload PASS**. Gerçek yakın/arkadaş videoları ve binary hashleri [teslim raporunda](../reports/P48-REPAIR-TOOLS-20261025.md). #206 `43e150d` olarak entegrasyona birleşti; son faz kabulü değildir. #189 tam hasarlı/onarılmış gövde seti ve #207 kusuru açık kalır; son ortak kabul #164'tedir. Aşağıdaki eski “prototip/atanmamış katalog/taslak PR” notları kendi tarihli kaynaklarına aittir.

25 Ekim teknik kanıt (ara-kabul erteleme kararı öncesi): #204 kamera REC/süre/vizör ve #205 HuntFirst entegrasyona birleşmiştir. #206 Mehmet el tutuşları/satın alma/gerçek kayıt reddi devam PR'ı açıktır ve taslaktır; `f0ae302` başında GitHub Unity/Windows, product-day ve real-world kontrolleri PASS. Yerel `2857678` kaynağında 1350/1350 EditMode, iki süreçli kazanılmış satın alma/dosya kilidi/retry/fresh-host reload ve tam ürün günü/yakın sefer/reload PASS. Son `f0ae302` yerel tekrarı PASS değildir: dört süreç raporunda hareket sıçraması hatası, iki süreç tekrarlarında tamamlanmamış raporlar vardır. Önceki kaynak kanıtı bu son tekrarın yerine yazılmaz; #206 merge edilmedi, #187 kapanmadı. Bu eski kabul bekleyişleri aynı günün sonraki açık kullanıcı kararıyla #164'e taşındı; güncel üretim sırası üsttedir. [Tasarım ayrıntıları mevcut işlere bağlandı](WORLD_QUALITY_DELIVERIES.md#25-ekim--kullanıcıdan-tek-tek-fikir-beklemeyen-tasarım-takibi); bu kanıt grafiklerin tamamlandığı anlamına gelmez.

23 Ekim kullanıcı talebi: Mehmet'in #187 kalan gerçek oturum testleri ilerletilir; mevcut kamera arayüzü kayıt kabulüyle başlayan sol REC/kırmızı ışık/süre, STBY ve açık vizör köşeleriyle geliştirilir. Bu dar kamera sunumu isteği şimdi uygulanabilir; #141/#159 veya P4.9–P4.12 kabulünü açmaz. Kayıt göstergesi client tuşuna değil host sonucuna bağlıdır; klip/evaluasyon/ödeme otoritesi korunur. Dört süreçte aynı-parça yarışı, gerçek guest kopma/yeniden katılma ve hızlandırılmış host saatiyle gerçek gün kapanışı ayrı development senaryosunda doğrulanır; test sonucu henüz bu notla verilmez. Mevcut `f0762f2` entegrasyonunun Unity/Windows, filo/boss, yaşayan dünya, ürün günü, 1/2/4 dünya ve üç gün CI koşuları geçti; #186 sözleşme hazırlığı kapalıdır, nihai ekip/görsel kabul açık kalır.

23 Ekim doğrulama: kamera REC/STBY/süre ve merkez vizör uygulandı. Son `86161d1` UI kaynağında Windows build, 1346/1346 EditMode, solo tam ürün günü ve fresh-host reload PASS; `515b54a` üzerinde iki süreçli tam ürün günü/reload ile dört süreçli aynı-parça yarışı, gerçek guest kopması, normal Lobby'den rejoin ve hızlandırılmış gerçek Midnight kapanışı PASS. Tamir sürücüsü/otoritesi son UI düzeltmesinde değişmedi. Ham raporlar, gerçek owner kamera/Canvas görüntüleri, klip ilk karesi ve kaynak eşlemesi [teslim raporundadır](../reports/P4-CAMERA-REC-REPAIR-20261023.md). #187'nin nihai kit/video/karma kabulü, #188/#189 ve #141/#159 açık kalır; bu kayıt CI/merge veya ayrı bilgisayar/insan kabulü değildir.

21 Ekim teknik aday `bf31302`: #190 fiziksel tamir, #194 kuru malzeme, #195 kıyı sıkışma düzeltmesi ve #196 S1 kızak aynı kaynakta doğrulandı. 1339/1339 EditMode, Windows build, dört süreçli taşıma/bırakma/geri alma/tamir, iki süreçli tam ürün günü + yeni host reload/gerçek clip ve tamir sonrası yakın sefer, dört süreçli integrated Boat PASS. Güvenli askı `repair-drop-0`'a bağlandı; istek replay reddi ve tamir geri bildirimi düzeltildi. [Rapor ve gerçek sonuç dosyaları](../reports/P48-INTEGRATION-20261021.md). Bu tarihli aday kanıtı merge/CI veya #141/#159/#187/#188/#189 nihai kabulü yerine geçmez; P5/P6 açılmaz.

19 Ekim kullanıcı kalite geri bildirimi: su/hareket, mercan ve habitat, balık model/animasyonu, derinlikte değerli av, bulunabilir boss, uzak sahil ve gerçek ev/dükkân mekânları ürün açığı olarak kaydedildi. [Dünya kalite teslimleri](WORLD_QUALITY_DELIVERIES.md), P4.7–P4.12 üst işleri altında Q01–Q14 ayrı oyun gösterimi ve kabul kapısını tanımlar. Mevcut faz/issue kapanmaz; bu plan turu oyun kodu, yeni sanat veya nihai görsel kabul teslimi değildir. Teknik boss kabulü ile bulunabilir/son kaliteli boss deneyimi ayrılır. Beş normal tür ve bir boss hedefi korunur; mevcut üç türün eşit 120 taban değeri derinlik ekonomisi kabulü değildir.

18 Ekim kullanıcı kapsam kararı: mevcut faz kabulünü kapatmadan **15 avlanabilir kıyı balığı** ve kullanıcının sağladığı **Tripo motorbotunun görsel entegrasyonu** ayrıca istendi. Bu iki dar içerik işi şimdi uygulanır; P4.7–P4.12'nin bütünü açılmaz. Balıklar mevcut levrek modeli/türünden 15 ayrı sahne nesnesidir; beş tür/gelişmiş ekosistem veya fiziksel sandal onarımı teslimi değildir. Motorbot `boat-2` görünümüdür; başlangıç sandalı `boat-1` ve satın alma zinciri korunur. Dünya sahnesi/balık yazımında Utku, görsel kaynak/uyumda Mert inceleme sahibidir; onların onayı üretilmez. Kanıt ve kalanlar [teslim raporunda](../reports/P4-FISH15-TRIPO-MOTORBOAT.md) tutulur.

Unity sürümü: `6000.3.23f1`.

19 Ekim #187 dar uygulama: PR #190'da gerçek E ile al/taşı/yerleştir, Q ile ortak askıya bırak/yeniden al ve üç kontrollü keser darbesinin sonunda tek katkı uygulanmıştır. v9 edinilmiş malzemeyi tamamlanmış katkıdan ayırır; eski 2/3 ve 3/3 kayıtları korunur. Yerel 1310/1310 EditMode, solo tam ürün günü/yeni süreçte reload, dört gerçek süreçte üç ayrı taşıyıcıyla iptal/geri alma/tamir ve iki süreçli Prep-Dive-Return tamiri PASS. İki süreçli gerçek yakın rota/binme/guest inme-yeniden binme/boş iskele/save-load ve iki süreçli tam ürün günü/yeni host reload da PASS; yeni CI koşuları sürüyor. Kaynaklar ve sonuçlar [#187 raporunda](../reports/P4-PHYSICAL-REPAIR-187.md) kaynaklarıyla izlenir. Mekanik tahta/keser/gövde/ses geçici sunumdur; #188/#189 nihai world/sanat ve #141/#159 ekip kabulü açık kalır. Bu istisna P5/P6'yı açmaz.

18 Ekim Mehmet ilerlemesi: #185 `6816fba` olarak `codex/p4-integration` içine birleşti. Bu kaynakta Unity test/Windows build job'u, günlük ürün döngüsü ve 1/2/4 süreçli fiziksel dünya + yeni host reload CI PASS doğrulandı. Bu not aynı workflow'un fleet/boss alt işleri veya gerçek ekip kabulü değildir. #170 GitHub'da kapalıdır; aşağıdaki eski tarihli bekleme notu tarihsel kayıttır. #186 için [somut tamir sözleşme önerisi ve sekiz maskenin geçiş tablosu](P48_REPAIR_CONTRACT_PROPOSAL.md), #173 için güncel kit/elde nesne ölçümü ve 2/2 EditMode kanıtı [Mehmet raporundadır](../reports/P4-MEHMET-REPAIR-PREP-186-173.md). R01/R02/R11 ve #141/#159 kabulü açık; #187 için ilk not hazırlık kaydıdır. Sonraki açık kullanıcı talimatı: “Evet, benim tamir işimi şimdi uygula”. Bu dar istisna ile yalnız #187 uygulaması açılmıştır; #141/#159 ve diğer faz kapıları açık kalır. Edinilmiş malzeme/son darbe ayrımı v9 kayıt ve `DeepDive-P4-5` protokolüyle uygulanır; #188/#189 nihai world/sanat kabulü üretilmez.

18 Ekim ek kullanıcı talebi: sağlanan üç FBX arşivinden uygun bina, sandal, ev eşyası ve balık görselleri şimdi oyuna bağlanır. 15 balığın beşi levrek, beşi ton balığı, beşi kırmızı mercan olur; önceki tek tür notu bu dar teslimle genişletilir. Yeni türlerde av/çekim/satış fiyatı ve ansiklopedi bağlantısı eklenir; tür başına yeni görev veya boss üretilmez. Kasaba yolları, ev etkileşimleri, dört koltuk ve satın alma otoriteleri korunur. P4.6/faz/insan kabulü kapanmaz; World değişiklikleri Utku, kasaba/kaynak/materyal değişiklikleri Mert incelemesine gider.

16 Ekim #157 teknik ilerleme: PR #169, kullanıcının doğrudan birleşim talimatıyla `72c5bbc` olarak `codex/p4-integration` dalına birleşti. Günlük Prep/Dive/Return/Lobby tek dünyada kalır; ilk dünya girişi ve yeni gün başlangıcı ev anchor'larını kullanır. Kaynak `989b556`: 1254/1254 EditMode, Windows build, aynı bilgisayarda gerçek 1/2/4 süreçli ev→dükkân→iskele→su→ev PC→uyku turu ve her koşudan sonra yeni süreçte kayıt açma PASS; PR CI test/Windows build kontrolleri de geçti. [Rapor](../reports/P4-CONTINUOUS-SESSION-157.md). Bu işlem diğer ekip üyeleri adına inceleme/kabul veya faz/issue kapanışı değildir.

16 Ekim birleşim sonrası kontrol: `72c5bbc` üstünde yeniden alınan Windows build ve iki gerçek süreçli fiziksel dünya turu PASS; aynı kampanya yeni host sürecinde gün 2/önceki özet/ev başlangıcıyla açıldı. Yeni alan görevleri: #170 Mehmet — tek oturumda tam günlük ürün döngüsü (#157 alt işi); #171 Mert — görsel örnek kiti; #172 Utku — yol ölçümü/örnek yerleşim; #173 Mehmet — yakın kamera/insan ölçeği/dört kişi geçişi (#159 alt işleri). [İş sırası ve kapılar](P4_NEXT_WORK_ORDERS.md). P4.7 araştırma/ölçüm/kaynak hazırlığı yapılabilir; oyun uygulaması #138/#140/#141 teknik temel kabulünü bekler. Yeni sanat/içerik ve ayrı bilgisayar/üç gün kabulü açık kalır.

## Ekip

16 Ekim Mehmet alan işi, PR #175: #170'in sıfır bakiyeden gerçek av/satış/kamera/klip/tekne/PC/uyku ve diskten açma zinciri `5cea97d` Windows build'inde aynı PC'de 1/2/4 gerçek süreçle PASS; üç kampanya da yeni host sürecinde doğru açıldı, tekrar yayın ikinci gelir üretmedi. İkinci avı engelleyen balık yaşam döngüsü ve arka koltuklar dolunca kuru iskeleden öndeki koltuklara binme sorunu düzeltildi. 1256/1256 EditMode ve Windows build PASS. [Rapor, klip ve süreç kanıtları](../reports/P4-PRODUCT-DAY-170.md). CI, Utku incelemesi, merge ve birleşmiş build kontrolü bekler; #170 açık kalır. #173 mevcut oyuncu/kamera/ev/tezgâh/iskele ölçüm hazırlığı [rapor ve ham ölçümle](../reports/P4-PLAYER-SCALE-173.md) teslim edildi; örnek kit, yakın görüntü ve görsel/dört kişi kabulü bekler. Ayrı PC/dört insan/üç gün ve #141 ölüm/00:00/host kaybı kabulü bu yerel koşularla kapanmaz. P4.6/P4.7 kapıları korunur.

| Rol | Kişi | GitHub hesabı | Ana alan |
|---|---|---|---|
| A | Mehmet | `mehmetalisahingm` | Oyuncu, ağ, ekipman kullanımı, capture ve araç hareket bağlantıları |
| B | Utku | `Utkuuzun14` | World, sualtı, canlılar, rotalar, keşif ve kamera hedef/world doğrulaması |
| C | Mert | `MertKAYAR` | Ev/kasaba, ekonomi, UI, save/load, kanal ve progression |

P4 birleştirme koordinatörü: **Utku**. Herkes kendi alanının kodunu, entegrasyon seam'ini ve gerçek co-op kanıtını birlikte teslim eder.

## Faz durumu

| Faz | Durum | Not |
|---|---|---|
| P0 | KAPALI | Ortak Unity temeli |
| P1 | KAPALI | Ağ oturumu / temel co-op |
| P2 | KAPALI | Oksijen, av, çanta ve güvenli dönüş |
| P3 | KAPALI | İnsan/kıyı/NPC/sandal/harita/kayıt-ekonomi temel döngüsü |
| P4 | **AÇIK** | Ev, keşif, medya, ileri ekipman/tekne, boss ve yaşayan dünya |
| P5 | KİLİTLİ | Hata, denge, performans ve sertleştirme |
| P6 | KİLİTLİ | Final teslim |

## P4.1 — Ev, gün ve keşif

**Durum: TAMAMLANDI / entegrasyonda.**

Teslim edilen ana parçalar:
- ortak ev, dört yatak, fiziksel uyku etkileşimi ve sabah normalize akışı,
- ortak saat, 00:00 kapanışı, erken uyku kapısı ve tek günlük özet,
- ortak depo ve kalıcı depolama,
- gün/gece world modeli,
- keşif hücreleri, derinlik bandı ve tür gözlem otoriteleri,
- keşif haritası/sis, ansiklopedi ve save/load,
- gerçek oyuncu/world binding'i, player/boat/ping harita bağlantısı.

Önemli birleşen PR'lar: `#91`, `#92`, `#93`, `#94`, `#95`, `#96`, `#97`, `#98`, `#99`.

## P4.2 — Çek, izle ve yayınla

**Durum: TAMAMLANDI. Üç ana teslim merge edildi ve birleşik acceptance kapısı #112 / #106 ile PASS olarak kapandı.**

### A — Mehmet · gerçek clip capture / playback
- PR `#104` merge edildi.
- Gerçek oyuncu kamerasından host-authoritative frame capture.
- Deterministik `recordingId -> clipId`.
- Yerel timestamp'li clip container, SHA-256 ve boyut manifesti.
- Güvenli dönüş sonrası `ClipArchive` kabulü.
- `ClipPlayback` seam'i.
- PR kanıtı: **812/812 EditMode PASS**, Windows build PASS ve gerçek 2-process koşuda oynatılabilir clip üretimi.

### B — Utku · recording world context
- PR `#105` merge edildi.
- `RecordingWorldContext`: subject kind, region, cell, depth band ve first-recording bilgisi.
- Gizli world/fish pozisyonu medya verisine sızdırılmaz.
- Mevcut species observation / exploration otoriteleri tüketilir; ikinci world authority yoktur.
- PR kanıtı: **856/856 EditMode PASS**.

### C — Mert · ev PC / kanal / medya save
- PR `#103` merge edildi.
- Ev PC arşivi, playback bağlantısı, başlık/yayın akışı ve ortak kanal.
- Aynı clip için duplicate yayın engeli.
- NPC veya kanal için tek ticari hak.
- Gün kapanışında izlenme/gelir settlement ve kalıcı medya kaydı.
- Gerçek 2-process `-Media` smoke host + client PASS; save/load sonrası tekrar ödeme/yayın yok.

### P4.2 kapanış kapısı

**KAPANDI.** Acceptance harness/raporu PR `#112` ile integration'a alındı; issue `#106` completed olarak kapatıldı.

Birleşik ürün akışında aynı güncel integration build'i üzerinde şu zincir doğrulandı:

1. Gerçek oyuncu kamerası ile kayıt başlatılır ve gerçek clip oluşur.
2. Recording world context clip manifestine aynı authoritative akışta bağlanır.
3. Güvenli dönüşten sonra clip ev PC arşivinde görünür.
4. Clip gerçekten playback edilebilir.
5. Geçerli clip kanala publish edilir; duplicate publish ikinci sonuç üretmez.
6. Gün kapanır; ertesi gün izlenme/gelir yalnız bir kez işlenir.
7. Oyun yeniden açıldığında clip, yayın, hak ve gelir state'i çoğalmadan geri gelir.
8. `-Explore`, `-Storage`, `-Day`, `-HomeSleep`, `-Trip` regresyonları korunur.
9. En az iki gerçek süreçte fixture'sız birleşik medya smoke PASS olur.

P4.2 acceptance tamamlandığı için **P4.3 aktif geliştirmeye açıldı**.

## P4.3 — Kamera ve büyük tekneler

**Durum: TAMAMLANDI / entegrasyonda.** PR #129, kabul edilen head `60e6306`, merge `515f5b6`. Merge sonrası kaynak ağacı aynı.

Gerçek iki süreçli filo satın alma/gerçek Reef/aktif seçim/restore; motorlu-resif ve araştırma-derin rota için binme → gidiş → demirleme → iniş/yeniden binme → dönüş → boş dock geçti. İki süreçte doğru gövde ve harita doğrulandı. #107/#108 kapalı; #109 önceden tamamlanmıştı. Eski PR #127, #129 tarafından karşılandı.

## P4.4 — Derin keşif ve boss

**Durum: TAMAMLANDI / entegrasyonda.** #124 final kabulü PR #129 ile geçti; #121/#122/#123 kapalı.

Gerçek iki süreçli akış: ansiklopedi → gerçek Reef → üç fiziksel iz → arena → iki ayrı oyuncunun zıpkın vuruşu → kuru güvenli dönüş → tek kalıcı boss completion → ikinci host açılışında restore. Aktif transient karşılaşma geri yüklenmiyor.

CI `37699987867` ve `37699982093`: Unity/EditMode + Windows build, P4.3 filo/rota ve P4.4 boss/restore kontrolleri SUCCESS. [Kapanış kanıtı](../reports/P4-3-P4-4-ACCEPTANCE.md).

Bu kanıt iki gerçek yerel/CI sürecidir; ayrı bilgisayar/internet, nihai sanat ve P4.6 üç günlük ortak kabul yerine geçmez. Başkaları adına manuel oynanış onayı üretilmedi. Kullanıcı iki ara teslimin kapanışını ve sonraki görevlerin açılışını istedi.

## P4.5 — Yaşayan dünya

**Durum: ARA TESLİM BİRLEŞTİ.** PR #135 merge `a1dc5c6`; Unity ve gerçek dünya CI #37922626883/#37922621369 SUCCESS; #130/#131/#132 kapalı. Ayrı bilgisayar ve nihai sanat kabulü bu sonuçtan türetilmez.

| Sahip | GitHub | Teslim |
|---|---|---|
| Mehmet | [#130](https://github.com/mehmetalisahingm/DeepDiveGame/issues/130) | Hafif rol etkileri, akıntı/hareket bağlantısı, ekip uyarıları ve pingler |
| Utku | [#131](https://github.com/mehmetalisahingm/DeepDiveGame/issues/131) | Sakin/rüzgarlı hava, gece davranışı, bir akıntı alanı, görev world uygunluğu |
| Mert | [#132](https://github.com/mehmetalisahingm/DeepDiveGame/issues/132) | Üç sipariş/üç sponsor, iki ev seviyesi/üç kasaba iyileştirmesi, rol UI/save ve dar denge turu |

Koordinatör Utku; hedef `codex/p4-integration`. P4.6 çalışması sürer; P5/P6 kilitlidir.

## Sıradaki ortak kapı

P4.6 #138/#140/#141 açık. PR #146 teknik kabul senaryoları merge edildi; `587cd17` başındaki Unity ve üç gün/mağaza/tekne/medya CI SUCCESS. PR #151/#152/#158 integration'a birleşti; son birleşim `a5acf2a`. Birleşim sonucu bütün ürün kabulü anlamına gelmez.

Kullanıcı üç kişi birlikte oynandığını ve genel oynanabilirliği onayladı. Dünya küçük, görsel kalite zayıf, yalnız tek balık gözlenmiş ve sandal 2/3 kalmış. Kullanıcının bildiriminden dört oyuncu/ayrı bilgisayar/üç gün veya nihai görsel kabulü üretilmez.

#153 dünya ölçeği, #154 görsel kalite, #155 tür görünürlüğü, #156 sandal yönlendirmesi ve #157 Mehmet hareket/ağ işleri açık ürün teslimleridir. #156'nın paneli elle keser/çivi tamiri sayılmaz.

**Yeni sıra:** P4.6 teknik temel → P4.7 kısa görsel örnek → P4.8 fiziksel sandal tamiri → P4.9 ortak el/beden eylemleri → P4.10 kasaba/ev → P4.11 canlı deniz → P4.12 gerçek nihai kabul. Hazırlıklar paralel; uygulama faz kapılarına bağlı. [Detaylı plan](PLAYER_EXPERIENCE_EXPANSION.md).

P4.7–P4.12 görevleri GitHub #159–#164 olarak açık; ayrıntılı sahiplik/başlama kapısı ilgili issue ve plan tablosundadır.

13 Ekim ayrıntılı planı: [oyuncu deneyimi](EXPERIENCE_DESIGN.md), [üretim/iş parçaları](PRODUCTION_BLUEPRINT.md), [ileriye dönük yol haritası](FUTURE_ROADMAP.md). R01/R02 gibi açık tasarım kararları kayıtlıdır; kalıcı onarım şeması seçilmiş veya gelecek P7–P10 açılmış sayılmaz.

# #406 (Demo D05): Dört günde 4 milyona yetişiyor mu?

24 Aralık 2026 · Mert · dal `p4/mert-406-demo-balance` · #404 (PR #423) dalının üstünde · Unity 6000.3.23f1 · Windows

Bu rapor hesap, benzetim ve tek kişilik gerçek oyun denemesidir. #406'nın istediği gerçek seans kanıtı değildir ve kabul yerine geçmez. Hiçbir fiyat, eşik veya kural değişmedi.

## Sonuç

- **Hesaba ve ölçümlere göre yetişiyor.** Dört sığ balık ve biyolüminesans olayı kusursuz çekilirse 4.100.000 abone eder. Bunun için yalnız 150 kredilik ilk kamera gerekir. Günde iki yayın sayıldığı için üçüncü günün yayınlarıyla tamamlanır.
- **Eli çok titreyen ekibe boss gerekiyor.** Bu ekip canlı balıkları çoğunlukla kalite 3 çeker: beş tür ve olay 3.126.250 eder. Kalite 3 boss klibiyle 4.476.250 olur. Yedi yayın gerekir, yani dört günün hepsi kullanılır. Bugün bunu bir açık atlatıyor: vurulmuş balık çekilebiliyor (2. nokta).
- **Para darboğaz değil.** İlk kamera iki balık. Boss için gereken üçüncü kamera zinciri 1.450 kredi, ilk tüple 1.550. Dört kişilik ekip bunu bir günlük avla karşılar.
- **Tekne gerekmiyor.** Bütün konulara kıyıdan yüzülerek gidiliyor.
- **#411'e veri:** beş tür, olay ve boss dört günde erişilebilir görünüyor, yeni bir çekim olayına gerek yok. Kesin cevabı gerçek seans verir.
- Dört nokta sahiplerinin kararını bekliyor (aşağıda). En görünür olanı: **kovalanan balık köşeye sıkışınca titriyor ve bu görüntü klibe giriyor.**

## Çekim: gerçek oyunda ölçülen

Tek gerçek host süreci, gerçek balık, gerçek yüzme hızı, gerçek kayıt kuralı. Dalgıcı test sürücüsü oynattı. Tablodaki sayı klibin kalitesi (1–4). Tam liste: [`real-game-takes.csv`](evidence/p406-balance/real-game-takes.csv).

| Tür | Alttan, ürkütmeden (kusursuz / sıradan / sakar el) | Kovalayarak | Vurup ölüsünü çekerek |
|---|---|---|---|
| Levrek | 3 / 3 / 2 | 4 / 4 / 3 | 4 / 4 / vuramadı |
| Ton balığı | 3 / 2 / 1 | 4 / 4 / 3 | 4 / 4 / vuramadı |
| Kırmızı mercan | 3 / 2 / 2 | 4 / 4 / 3 | 4 / 4 / 4 |
| Orfoz | 3 / 2 / 2 | 4 / 4 / 4 | 4 / 4 / 4 |
| Fener balığı (üçüncü kamera) | 4 / 3 / 3 | 4 / 4 / 3 | 4 / 4 / 4 |

"Sıradan" el 0,2 saniye geç kalıyor ve 4 derece titriyor, "sakar" el 0,35 saniye ve 8 derece. Bu iki el **varsayımdır**, oyuncu ölçümü değildir.

Aynı kurallarla her satır için 200 çekim benzetildi ([`film.csv`](evidence/p406-balance/film.csv)). Sonuç gerçek oyunla uyuşuyor: kovalayan sıradan el çekimlerin %88–100'ünde kalite 4 alıyor, sakar el hepsinde en az 3 alıyor. Sakar elin kalite 4 oranı canlı balıkta %2–6 (yerinde saklanan orfozda %65), vurulmuş balıkta %62–77, sabit duran olayda %93. Boss satırı #416 taslağının sayılarıyla hesaplandı. #416'nın kendi gerçek koşusunda da boss kalite 4 çekilmişti.

## Gün gün

| Gün | Yapılacak | O günün yayını | Toplam |
|---|---|---|---|
| 1 | İki balık sat, ilk kamerayı al. Levrek ve ton balığını çek (4 m). | 2 | 1.640.000 |
| 2 | Kırmızı mercan ve orfozu çek (12 m). | 2 | 3.280.000 |
| 3 | Dalıştan 45 saniye sonra 20 saniye açılan olayı çek. | 1 | **4.100.000** |
| 4 | Yedek gün, ya da boss. | | |

- İlk kamera 20:00'de hâlâ çekiyor, 20:30'da artık çekemiyor. Fener balığı ve boss gündüz de üçüncü kamerayı istiyor ([`light.csv`](evidence/p406-balance/light.csv)).
- Boss yolu: 24 Aralık boss koşularında dalgıç kıyıdan resife, üç ize ve arenaya yaklaşık 45 saniyelik havayla ulaştı. Başlangıç tüpü 120 saniye. #416'nın ilk koşusunda çekim, dövüş ve dönüş için bu yetmedi, 100 kredilik ilk tüp alınınca yetti.
- Günlük av geliri için depodaki eski çalışma varsayımı kullanıldı: dalgıç başına günde 4 balık, balığı 120 kredi.
- Günde iki sayılan yayın #407'deki çalışma değeridir. #411 bunu değiştirirse tablo da değişir.

## Kilitlenme var mı?

| Durum | Ölçülen | Kilit mi? |
|---|---|---|
| Havası biten dalış (gerçek oyun) | O dalışın klibi gitti. Para ve kamera kaldı. Sonraki dalış 2 saniye sonra tam havayla açıldı. | Hayır |
| Herkes denizdeyken 22:00 oldu (2 süreç) | İki dalgıç kayıp sayıldı, 2, 3 ve 4. günler oynandı, sonuç ekranı geldi. | Hayır |
| Misafir koptu ve döndü (2 süreç) | Aldığı kamera yok oldu: `client2=[camera-basic] -> client4=[]` | Hayır, ama bütün ekipmanı gider. Boss kamerası alınmışsa yalnız o 1.450 kredi. |
| Rüzgârlı gün | Her kampanyada 2. ve 4. gün (tohum sabit: 17). Yalnız teknenin derin rotası kapanıyor. | Hayır |
| Boss çekilmeden öldürüldü | Boss kalıcı olarak "tamamlandı" oluyor ve #416 ölü bossu çektirmiyor. | Oyun sürer. **Eli titreyen ekip canlı balıkla 3.126.250'de kalır, hedefe ulaşamaz.** |

## Karar bekleyen dört nokta

1. **Köşeye sıkışan balık titriyor (Utku, `FishMotion`).** Balık evinden 10 metre uzaklaşınca kaçış yönü reddediliyor ve eve dönüyor, bir sonraki adımda yine kaçıyor. Orfoz dışındaki dört türde saniyede 39–47 ters dönüş ölçtüm. Balık sınırı geçemediği için dalgıç 2 metreye kadar sokulabiliyor, kusursuz klip muhtemelen bu yüzden kolay. Önerim sınır boyunca kaydırmak veya kararı yarım saniye tutmak. Düzeltme çekimi zorlaştırabilir, sonra bu ölçüm yeniden çalıştırılmalı.

   ![Aynı balık, art arda altı fizik adımı](evidence/p406-balance/chased-fish-flips.jpg)

2. **Vurulan balığı çekmek canlısından kolay (Utku, karar Mehmet).** Ölü balık olduğu yerde asılı kalıyor ve kalite 4 veriyor ([kare](evidence/p406-balance/dead-fish-filmed.jpg)). Eli titreyen ekip böylece dört ölü balık ve olayla, ilk kamerayla ve boss'a hiç gitmeden 4.100.000'e ulaşabilir. `RecordingSession` içindeki yorum hedef ölünce çekimin düşeceğini söylüyor, ama bunu yapan kod yok. Önerim ölü balığın çekilememesi. Sıradan eli etkilemez, çünkü canlı balık ona da kalite 4 veriyor.
3. **Boss önce çekilmeli (Utku #416, Mehmet).** Bir kişi çekerken üç kişi aralıksız vurursa boss hesapla 4,6 saniyede ölüyor (24 can, vuruş 1, 0,65 saniye ara). #416'da kalite 3 için 6, kusursuz için 9 geçerli saniye gerekiyor. Önerim arenada "önce çek" uyarısı veya bossun yeniden çekilebilmesi. Kural seçilince uyarı metnini ben eklerim.
4. **Kopan misafirin ekipmanı (Mehmet, #363 ve #402).** Ekipmanı geri veren `TryRebindDisconnectedDiverState` yazılmış, ama onu çağıran kod hiçbir dalda yok. O zamana kadar pahalı kamerayı host almalı: kayıt dosyası da yalnız host'un ekipmanını saklıyor.

## Eklenenler

- `tools/Test-P406-FilmTrial.ps1`: gerçek oyunda çekim denemesi. Üç el ve üç yöntemden seçilir, `-Tactics chase,blackout` başarısız dalışı ölçer.
- `P406DemoBalanceProbe.Run`: benzetim tablosu, yaklaşık bir dakika. Balık, kamera veya ışık sayısı değişince yeniden çalıştırılır.
- `P406DemoBalanceTests` (5 test): hedefin dayandığı hesabı korur. Biri kırılırsa değişiklik yanlış olmayabilir, ama 4 milyon yolu yeniden düşünülmelidir.
- `-DemoDrop` koşusu artık misafirin kopmadan önceki ve sonraki ekipmanını rapora yazıyor.

Oyun koduna dokunulmadı.

## Doğrulama

| Kontrol | Sonuç |
|---|---|
| Tam EditMode | **1876 / 1877.** Tek kırık yerelde hep düşen `TheKilimHasItsArtTexture…` (LFS dosyası bu makinede yok). |
| Gerçek oyunda çekim, 5 tür × 3 yöntem × 3 el | 45 denemenin 43'ünde klip alındı. Sakar el iki türde balığı 25 saniyede vuramadı. |
| Başarısız dalış, 1 süreç | iki koşu, aynı sonuç |
| `-DemoDays -DemoDrop`, 2 süreç ve yeniden açılış | geçti, iki koşuda da misafirin kamerası kayboldu |

Denemelerde kamera parası etiketli test parasıydı, dalgıç balığın 5–8 metre yakınına kondu ve havanın bitmesi beklenirken zaman 8 kat hızlandı. Kameralar gerçek satın alma yolundan geçti. Başarısız dalış ve kopan misafir kayıtları: [`other-runs.json`](evidence/p406-balance/other-runs.json).

## Doğrulanmadı

- Dört gerçek oyuncu, ayrı bilgisayar ve internet. #406'nın kabulü ve #410 bunu istiyor.
- Gerçek oyuncunun eli, balığı bulma süresi ve olayı zamanında yakalayıp yakalayamadığı.
- Yeni kayıttan başlayıp para kazanarak dört günün baştan sona oynanması.
- Titremenin misafir ekranındaki görünüşü. Ölçüm host'ta yapıldı.
- Tamir ve tekne alımının süresi. Hedef için gerekmediğinden hesaba girmedi.

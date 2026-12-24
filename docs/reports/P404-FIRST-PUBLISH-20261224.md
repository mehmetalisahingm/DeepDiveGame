# #404 (Demo D06) — İlk görev, kamera geri bildirimi ve kanal ilerlemesi

24 Aralık 2026 · Mert · dal `p4/mert-404-first-publish` · D04 (#407) dalının üstünde · Unity 6000.3.23f1 · Windows

Kabul/PASS iddiası yoktur. #404'ün "yeni oyuncu yardımsız ilk yayını tamamlar" şartı gerçek oyuncu ister.

## Ne değişti

| Parça | Nerede | Not |
|---|---|---|
| Sıradaki adım | `FirstPublishGuide`, `FirstSessionObjectiveView` | İlk av → satış → kamera → kayıt → PC'de yayın → uyku. İlk yayın sonuçlanana kadar görünür. Yeniden açılışta da doğru adımı gösterir. F2 gizler. |
| Panelin yeri | `FirstSessionObjectiveRules` | Panel DEPO/PARA/BEKLEYEN satırlarının altında kalıyordu ve okunmuyordu. Yanlarına taşındı. |
| Çekim sırasında | `RecordingFeedbackTracker`, kamera HUD'u | "COK KARANLIK", "KADRAJ DISI", "COK UZAK"... Host'un ölçümüdür, yalnız çeken görür. |
| Çekim bitince | `recording-result-v2` | "KAYIT TAMAM - KALITE 2/4: zayif kadraj..." ya da "KAYIT SAYILMADI: erken durdu...". |
| PC, demo | `HomePcView` | Klip yayınlanmadan önce: "BEKLENEN: +820.000 abone" ya da "PUAN KATMAZ: bu konuda daha iyi yayin var". |
| Oda ekranı (#363) | `SessionRoomUI.Readable` | "WrongPhase" yerine "Ekip su an seferde. Host 'Odaya don' deyince yeniden katil." |

22:00 uyarısı D01'de (#421) geldi. Kamera mesajları İngilizceden Türkçeye çevrildi. Çekim kalitesi, süre ve ödeme kuralları değişmedi.

Başkasının dosyaları: Mehmet — `NetworkPlayer` (1 alan), `RecordingNetworkBridge`, `FirstSessionObjectiveView`. Utku — `RecordingSubject` (örnekleri dinleyen satırlar).

## Doğrulama

| Doğrulama | Sonuç |
|---|---|
| Tam EditMode | **1871 / 1872.** Tek kırık yerelde hep düşen `TheKilimHasItsArtTexture…` (LFS işaretçisi). |
| `-Record`, 2 gerçek süreç | geçti: misafir gerçek çekimde canlı ipucunu ve "KALITE 2/4: zayif kadraj" sonucunu aldı |
| `-Media` ve tam oyun `-Day`, 2 süreç, yeniden açılışla | geçti |
| `-DemoDays`, 2 süreç | geçti |
| `-DemoDays -DemoDrop`, 2 ve 4 süreç (#402) | geçti: misafir 3. gün ortasında koptu, reddedildi, döndü ve herkesle aynı sonucu gördü. Yeniden açılışta sonuç aynı. |

`-Media` ve `-Day`, oda mesajlarından önceki derlemede koştu; aradaki değişiklik oda ekranı metni ve test sürücüsüdür.
İlk `-DemoDrop` ve `-Record` koşuları kaldı. Sebepleri test sürücüsündeydi (misafir yeniden denemiyordu, host çekim yapmadığı halde sınanıyordu, günler arka arkaya kapanıyordu) ve düzeltildi.

Görüntü: [rehber paneli](evidence/p404-first-publish/guide.jpg).

## Açık konu (Mehmet, #363)

Oda yalnız lobi fazında katılım kabul ediyor. Gece kapanışı ekibi eve taşısa da faz `Return`'de kalıyor; kopan misafir, host "Odaya dön"e basana kadar giremiyor. #363 denizde kopanın dönebilmesini istiyor. Ağ kuralını değiştirmedim, yalnız mesajı okunur yaptım.

## Yapılmadı

- Yardımsız yeni oyuncu denemesi yapılmadı.
- Karanlık, engel ve uzaklık ipuçları birim testinde; gerçek süreçte yalnız koşunun ürettiği çekim görüldü. Kamera HUD'undaki yeni metinlerin ekran görüntüsü alınmadı.
- Ev panosuna ilk görev satırı eklenmedi; pano D04'teki 4 milyon hedefini gösterir.

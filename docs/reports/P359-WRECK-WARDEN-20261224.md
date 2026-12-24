# #359 — Batığın Bekçisi: özgün model, hareket, ses ve saldırı işaretleri

24 Aralık 2026 · Mert · dal `p4/mert-359-warden-model` · taban `226a1ee` · Unity 6000.3.23f1 · Windows

Kabul/PASS iddiası yoktur; nihai kabul #164'tedir.

## Önemli: boss henüz saldırmıyor

Issue "mevcut üç saldırı"dan söz ediyor. Kodda ve uzak dalların hiçbirinde boss saldırısı yok: `BossEncounterAuthority` yalnız evre ve can tutuyor, oyuncuya hasar veren çağrı yok. Saldırı ve hasar kuralı Utku ile Mehmet'in alanı olduğu için eklemedim. Üç hazırlık, darbe ve zayıf nokta görünümü hazır; `WardenCues.Bind` ile bağlanır (CONTRACTS, "Batığın Bekçisi sunumu — #359"). **Bağlanana kadar oyuncu bunları görmez.** Bugün oyunda görünen: devriye, uyarı, vurulma ve yenilgi.

## Ne eklendi

| Parça | Nerede | Not |
|---|---|---|
| Model | `P359WardenBuilder` → `Resources/WardenKit` | Sırtında kırık tekne gövdesi, bir kolu kıskaç, diğeri çapa, önünde fener. 5.922 üçgen, 31 renderer, 8 malzeme, doku yok. |
| Rig | `WardenRig` | Eklemli zırh parçaları. Altı bacak eğimli tabana basar, gövde dönünce adım atar. |
| Hareket | `WardenPose` | Aynı durum, ilerleme ve zaman her süreçte aynı duruşu verir. |
| Ses | `WardenSounds` | Dokuz ses, kodla üretilir. Üç hazırlığın ritmi ve tizliği farklı. |
| Bağlantı | `WardenView`, `P4WardenCues` | Eski kapsülün yalnız görüntüsü kalkar; vuruş ve çekim hedefi aynı kapsüldür. |

Üç saldırı farklı uzuvla anlatılır: **kıskaç** yukarı kalkar, **çapa** geriye çekilir, **fener** saldırısında gövde çömelir ve ışık büyür. Vuracak kolun dikenleri parlar.

**Görünme anı değişti.** Boss yalnız oyuncu arenaya girince beliriyordu: son izden gelen dalgıç için yaklaşık 3 m, en fazla 4,5 m önünde. Artık üçüncü izden sonra uzaktan görünür ve 13 m'de uyarır. Host `Active` yapana kadar vurulamaz; ilerleme, ödül ve savaş başlatma aynıdır.

## Doğrulama

| Doğrulama | Sonuç |
|---|---|
| Tam EditMode | **1851 / 1852.** Tek kırık yerelde hep düşen `TheKilimHasItsArtTexture…` (LFS işaretçisi). 10 yeni test. |
| Gerçek boss kabul koşusu, 2 süreç + yeniden açılış | geçti: iki oyuncu yüzerek geldi, vurdu, güvenle döndü, sonuç kaydedildi. İki süreç de uyarı ve yenilgiyi gördü. |
| Aynı koşu, görüntülü (`-WardenFrames`) | geçti |
| Arena kare süresi, RTX 4050 Laptop, 1280×720 | modelle 3,13 ms, modelsiz 2,94 ms (ortalama, 600'er kare, dönüşümlü); önceki koşuda 3,12 / 3,00 ms |

İlk görüntülü koşu kaldı: test kodum ölçüm için modeli kapatınca kendi referansını kaybediyordu. Düzeltildi, koşu tekrarlandı.

## Görüntüler

- Uzaktan siluet: [gündüz, 12 m](evidence/p359-warden/approach-12m.jpg) ve [gece, 13 m](evidence/p359-warden/approach-night.jpg)
- [Gündüz](evidence/p359-warden/day.jpg) ve [gece](evidence/p359-warden/night.jpg): uyarı, kıskaç, çapa, fener, açık çekirdek
- [Gece, hareketli](evidence/p359-warden/night.gif)

**Etiketli test düzeni:** Saldırı ve zayıf nokta kareleri gerçek arenada, oyuncunun kamerasından alındı. Saldırı durumunu ise test sürücüsü verdi. Saat geceye alındı ve tüpler dolduruldu. Uzak karelerde saldırı durumu bağlı değildi; görünen, ürünün kendi davranışıdır.

## Yapılmadı / doğrulanmadı

- Sesleri kulakla dinlemedim; koşular sessizdi. Testler yalnız duyulur düzeyde ve birbirinden farklı olduklarını denetler.
- Hasar anı ile hareketin iki oyuncuda uyuştuğu gösterilemedi: hasar yok.
- "Yavaş devriye" yerinde dönüp etrafı taramadır. Hedef kapsülü sabit olduğu için model yer değiştirmez; hedef taşınırsa model onu izler.
- Zayıf nokta yalnız görüntüdür: bugün kapsülün her yerine vuruş aynı hasarı verir.
- Araştırma klibi Utku'nun taslak #416 PR'ında; bu dalda yok, birlikte denenmedi.
- 4 oyunculu koşu, zayıf ekran kartı ve gerçek oyuncu değerlendirmesi yapılmadı.
- Ganimet ve araştırma trofesi modeli bu işin dışındadır.

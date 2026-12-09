# #358 — Ticaret caddesinin cepheleri, vitrinleri ve gündüz/gece sokak ışığı

9 Aralık 2026 · Mert · dal `p4/mert-358-street-facades` · taban `p4/mert-357-fisher-shop` (PR #413, henüz birleşmedi) · Unity 6000.3.23f1 · Windows

Kabul/PASS iddiası yoktur; nihai ortak kabul #164'tedir.

## Başlangıç durumu (gerçek Windows oynatıcısı, `before-*`)

Ekipman mağazası ve balıkçının ön cepheleri (kapı, tente, tabela) zaten vardı. Sokağa **bakan** yüzler ise boştu: iki mağazanın sokağa bakan yan duvarları düz sıva, iki hizmet tezgâhı ("Kayıt Alıcı", "Tekne Satıcı") çıplak yeşil kutu, arkaları ve iç yanları kocaman boş duvar (`before-street-south-dusk.jpg`). Geceleri sokağa hiç pencere ışığı sızmıyordu.

## Ne değişti

| Parça | Nerede | Not |
|---|---|---|
| **Cephe paketi** | `Resources/CityKit/StreetFronts` (prefab), `P358StreetFrontsBuilder` | Dünya koordinatında pişirilir; yerleşimi yerleşik mağaza prefablarının gerçek dış duvar çizgisinden (`OuterWall`) ve `ContinuousTownLayout` sabitlerinden okur. Menü: DeepDive > P4.10 > Build street fronts. |
| **Ekipman ve balıkçı yan duvarları** | aynı prefab | Her duvara 2 zemin + 3 üst kat panjurlu pencere (pervaz, çiçek sandığı), kat kuşağı, taş kaide, duvar feneri, köşede çıkma tabela. Ekipman: pas kırmızısı panjur + mavi plaka (EKIPMAN); balıkçı: deniz yeşili panjur + turuncu balık (BALIKCI). Eski pencereyle çakışmaz. |
| **İki hizmet tezgâhı** | aynı prefab | Arka duvarda 2 pencere + üst pencere + servis kapısı + isim plakası + fener; iç yanda 2 pencere + kuşak + kaide + çıkma tabela. Kayıt Alıcı: kiremit kırmızısı beşik çatı, kehribar panjur, film makarası tabelası. Tekne Satıcı: lacivert düz çatı + 4 köşe sütunu, bordo panjur, dümen simidi tabelası. İki tabela birbirinin önünü kesmez (biri ön, biri arka köşede). |
| **Gün/gece** | `DressingLighting` (mevcut) | 20 pencere camı gündüz açık mavi, gece sıcak sarı. 4 fener (4 gerçek zamanlı nokta ışık, gölgesiz) paylaşılan günü izler; yeni saat yok. |
| **Yerleşim** | `TownDressing.Place` | Köy mimarisiyle aynı yerde, idempotent. Prefab yoksa kasaba eskisi gibi çalışır. |
| **Eski kusur (#357 kaynaklı)** | `VillageArchitecture.prefab` yeniden pişirildi | #357 balıkçı ile tekne satıcısının yerini değiştirmişti; mimari prefab eski konumlarla kalmıştı (balıkçı tentesi tekne satıcısının üstünde, tekne satıcısı tentesi balıkçı dükkânının içinde). `P410VillageArtTests.MarketCanopiesClear…` bunu yakalıyordu. `P410VillageArchitectureBuilder.Build` ile yeniden üretildi. |

Her şey yalnız görüntüdür: **collider, rigidbody, ağ nesnesi yok**; yürüme, rota, servis menzili değişmez. Tabelalar zeminin 2,5 m üstünde asılı (en alt kenar) — yürüyen oyuncunun başına girmez.

## Varlık kaynağı / lisans

Yeni harici varlık yok. Ahşap/taş/metal yüzeyler depodaki Quaternius MegaKit malzemeleri (CC0, #357'de kayıtlı), geri kalanı ilkel şekiller ve düz renkli malzemeler (`Materials/Front_*`). Yazılar `DepthTestedText` (derinlik testli) ile.

## Doğrulama

| Doğrulama | Sonuç |
|---|---|
| Tam EditMode | **1841 / 1842.** Tek kırık: `P410VillageArtTests.TheKilimHasItsArtTextureAndStaysBelowFootClearance` — `CoastalKilim.png` bu makinede LFS işaretçisi olarak kalıyor (`git lfs pull` nesneyi getirmiyor), halı dokusu null. Cepheyle ilgisi yok; #357 dalında da aynı şekilde kırık. |
| Yeni `P358StreetFrontsTests` (6) | geçti: yalnız görüntü (collider/gövde/ağ yok), dört bina da kendi cephesi + adıyla, pencere/fener gece-gündüz, tabelalar baş üstü, sokak bloğu içinde, `TownDressing` bir kez yerleştirir |
| `MarketCanopiesClear…` | #357'den kalan kırık; mimari prefab yeniden üretilince **geçti** |
| Kasaba (`TownLookProbe`, gerçek Windows oynatıcısı, RTX 4050 Laptop, D3D11, Ultra) | renderer **2245 → 2627** (+382); üstten gündüz ort. **1,90 → 1,98 ms** (p95 2,26 → 2,33). Kayıtlar: `evidence/p358-street-fronts/probe-before.log`, `probe-after.log` |
| Gündüz/akşam/gece görüntüleri | `evidence/p358-street-fronts/` (`before-*` / `after-*`): sokak kuzeye, sokak güneye, kasaba üstten |

## Yapılmadı

- **2/4 gerçek oyuncunun** kapı ve yaya rotalarında yürüdüğü canlı tur yapılmadı. Yerine yalnız: cepheler collider içermez ve `P4RouteBaselineTests` / `ContinuousTownWalkTests` (gerçek CharacterController) tam EditMode'da geçer.
- Dükkân içi/ev kapısı cepheleri yeniden çizilmedi (zaten girilebilir prefablar; kapsam dışı bırakıldı).
- Kayıt/ekipman satıcısının vitrini: tezgâhların ön yüzü (müşteri tarafı) olduğu gibi bırakıldı; yalnız sokağa bakan sırt/yan yüzler işlendi.
- Ayrı bilgisayar / insan değerlendirmesi: **yapılmadı** (#164).

# Yola Çık

4 kişilik co-op araba sürme prototipi. Unity 6000.3.10f1, URP, Netcode for GameObjects 2.14.

## Oynamak

`Assets/Game/Scenes/Drive.unity` sahnesini aç ve Play'e bas ya da `Builds/YolaCik/YolaCik.exe` dosyasını çalıştır.

**Steam ile (farklı evlerden):** herkeste Steam ve oyun açık olmalı, oyuncular Steam'de arkadaş olmalı.

- Bir kişi **Oyun kur** der, Esc menüsünden arkadaşlarını **Davet et** ile çağırır.
- Oyun, diğerlerinin ana menüsünde **Arkadaşlarının oyunları** altında çıkar. **Katıl** derler.

**Aynı ağda (Steam'siz):** ana menüde **Aynı ağda oyna**'ya bas.

- Bir kişi **Oyun kur** der. Esc menüsünde arkadaşlarına vereceği IP adresi yazar.
- Diğerleri bu IP'yi girip **Katıl** der (UDP 7777).
- Tek bilgisayarda denemek için exe'yi birkaç kez aç, adresi `127.0.0.1` bırak.

| Tuş | Yaya | Şoför |
|---|---|---|
| WASD | yürü | gaz, fren/geri, direksiyon |
| E | kapı, koltuk, bagaj, eşya al; basılı tut: doldur, kaldır, tamir, tuvalet | kapı, inme |
| 1-6, tekerlek | eşya seç | eşya seç |
| Sol tık | ye, iç, arkadaşına ver | ye, iç |
| G / B | eşyayı at / çantayı bırak | camdan at |
| Boşluk | zıpla | el freni |
| F | | motoru çalıştır, durdur |
| Shift / R | koş | R: arabayı düzelt |

**Gamepad** takılıysa kendiliğinden çalışır, ekrandaki tuş adları da ona göre değişir (Xbox adlarıyla):

| Tuş | Yaya | Şoför |
|---|---|---|
| Sol / sağ çubuk | yürü (bas: koş) / bak | direksiyon / bak |
| RT, LT | | gaz, fren ve geri |
| X | E tuşu, basılı da tutulur | E tuşu |
| A / Y | zıpla / | el freni / motor |
| B, LB RB | kullan, eşya seç | kullan, eşya seç |
| Yön tuşları | aşağı: eşyayı at, sol: çantayı bırak | aşağı: camdan at, yukarı: arabayı düzelt |
| Start | menü | menü |

Binmek: kapıya E, koltuğa E, kapıya tekrar E. İnmek: kapıya E, açık boşluğa bakıp E.

## Sürüş

- **Zemin:** toprak yol sıkı tutar. Yolun kenarı gevşektir, çimen kaydırır ve yavaşlatır.
- **Arkadan itiş:** virajda gaza yüklenince arka açılır. Direksiyon kaymaya kendiliğinden biraz karşılık verir, gazı bırakmak arabayı toplar. Bu yardım 65 km/sa üstünde azalır.
- **Yol:** düz bölümlerin arasında çukurlar, tümsekler ve çamurlu su birikintileri vardır.
- **Çarpma:** herkes duyar ve sarsılır. Sert çarpmada yolcuların elindeki eşya fırlar.
- **Vites** otomatiktir: 4 ileri, 1 geri. Gaz ve fren tuşa basınca kademeli artar.
- **Marş:** F'ye bas ya da gaza bas. Motor yaklaşık 1 saniyede çalışır, hasarlıysa daha geç. Sert çarpmada stop eder, şoför inince kapanır.
- **Son 1,5 litrede** motor öksürür ve tekler, benzin bitince durur.
- **Ağırlık:** yolcular (85 kg), bagaj ve benzin arabayı ağırlaştırır. Dolu araba yavaş hızlanır, geç durur, virajda daha çok yatar ve daha az döner. 150 kg üstü yük göstergede yazar.

## Hasar ve tamir

- **Çarpma** motoru zayıflatır, direksiyonu bir yana çektirir, kaportayı ezer. Yarının altına düşen motor duman çıkarır ve tekler. Harap motor bile çalışır, yalnızca çok yavaştır.
- **Lastikler** çukura hızlı girince ve yakın çarpmalarda yıpranır, sonunda patlar. Patlak lastik arabayı yavaşlatır ve o yana çeker. Hız göstergesinin üstünde neyin bozuk olduğu yazar.
- **Teker değiştirmek:** arabayı durdur, bagajdan krikoyu al, tekerin başında E'yi basılı tut. Sonra tekeri sök, yere bırak, yedeği bagajdan getir, tak ve krikoyu geri al. Araba krikodayken gitmez.
- **Motoru onarmak:** cebinde tamir takımı varken kaputun önünde E'yi basılı tut. Takım 3 kez kullanılır; motoru, direksiyonu ve kaportayı birlikte düzeltir.
- **Bagaj:** arkadan E ile aç. 2 teker, 2 bidon ve 6 küçük eşya sığar. Elindekini koymak için boş yere, almak için eşyaya bak. Kapağı kapatmak için kapağa bak. Bagaj açıkken sert çarparsan bir eşya düşer.

Yolculuğa bagajda yedek teker, bidon, kriko ve tamir takımıyla çıkılır. Benzinlikte yenileri vardır. Hasar ayarları `CarDamage.cs` içindedir.

Sürüş ayarları `Car.cs` (**Feel**, **Grip**, **Help in a slide**) ve `Engine.cs` içindedir. Değiştirince `Tools/playtest.sh <klasör> drive` hızlanma, fren ve kayma açılarını ölçer.

Esc menüsündeki **Kamera hareketi** ayarı baş hareketini ve sarsıntıyı azaltır ya da kapatır. **Ses** ve gamepad takılıyken **Titreşim** de oradadır.

## Hayatta kalmak

- **Tokluk ve su** azalır. Biri biterse bayılırsın. Arkadaşın **ilk yardım çantasıyla** 90 saniye içinde kaldırabilir. Kimse gelmezse ölürsün: eşyaların olduğun yerde kalır, benzinlikte uyanırsın. Ayakta kimse yoksa bu 8 saniye sürer.
- **Tuvalet** yedikçe ve içtikçe dolar. Benzinlikteki WC'yi ya da bir çalıyı kullan. Çalıda tuvalet kâğıdın yoksa veya altına kaçırırsan kötü kokarsın; çeşmede yıkanırsın.
- **Eşya:** 2 cebin var. Sırt çantası 4 yer daha açar, bırakılınca içindekiler onunla kalır.
- **Benzin:** bidonu bagajdan al, sol arkadaki depo kapağında E'yi basılı tut. Boş bidonu benzinlikteki pompada doldur.

Benzinlik, başlangıçtan ileri doğru yaklaşık 170 metrede. Rafları 90 saniyede bir yenilenir.

Süreler `Player` prefabındaki **Needs**, yakıt `Car` prefabındaki **Fuel**, yiyecek değerleri `Items.cs` içinde ayarlanır. Prefablar yeniden oluşturulunca Inspector değişiklikleri silinir; kalıcı değişikliği kodda yap.

## Renkler

Tek kaynak: [Lost Century](https://lospec.com/palette-list/lost-century) (SurrealEmber, 16 renk) ve bu renklerin açık/koyu tonları.
Yeni renk eklerken `Scripts/Palette.cs` (kod), `UI/Theme.uss` (arayüz) veya `ArtSource/lib.py` (modeller) içinden seç.

Modellerin rengi köşe renklerindedir; açık-koyu geçişi, kenar parlaması ve köşe gölgeleri Blender'da bu renklere işlenir. Kumaş, tahta, metal gibi yüzeylerin dokusu ortak iki resimden gelir (`Art/Surfaces_Mask.png`, `Art/Surfaces_Normal.png`). Hepsini tek shader çizer: `Shaders/Stylized.shader`; zemininki `StylizedGround.shader`.

## Kod

| Dosya | Görevi |
|---|---|
| `Player.cs` | yürüme, bakış, E etkileşimi, koltuk |
| `PlayerBody.cs` | vücut pozu: yürüyüş, oturma, eller direksiyonda, ayaklar pedalda |
| `Car.cs` | kapılar, araba fiziği ve sürüş ayarları (Inspector'da "Feel", "Grip") |
| `Engine.cs` | motor devri, tork ve otomatik vites |
| `CarLoad.cs` | yolcuların, eşyaların ve benzinin ağırlığı, ağırlık merkezi |
| `CarEffects.cs` | motor, marş, lastik, tümsek ve çarpma sesi, toz, egzoz, su sıçraması |
| `GameInput.cs`, `Rumble.cs` | klavye, fare ve gamepad; gamepad titreşimi |
| `CarCrash.cs` | çarpmanın şiddeti, elden fırlayan ve bagajdan düşen eşyalar |
| `CarDamage.cs` | motor, direksiyon, lastik ve kaporta hasarı, duman |
| `CameraFeel.cs` | arabadayken baş hareketi, sarsıntı, hızla genişleyen görüş |
| `Atmosphere.cs` | vadideki pusun rengi ve yüksekliği |
| `Options.cs` | oyuncunun ses ve kamera ayarı |
| `RoadPath.cs` | yolun ve su birikintilerinin yeri, zeminin ne kadar gevşek olduğu |
| `CarSync.cs` | arabanın hareketini, pedalları ve motor devrini yolculara akıcı biçimde aktarır |
| `Item.cs`, `Items.cs` | eşyanın nerede olduğu, düşmesi; eşya türleri ve değerleri |
| `Inventory.cs` | cepler, çanta, alma, atma, kullanma |
| `Needs.cs` | açlık, susuzluk, tuvalet, bayılma |
| `Station.cs` | benzinliğin rafları ve başlangıç eşyaları |
| `GameSession.cs` | oyun kurma, katılma, 4 kişi sınırı |
| `SteamRoom.cs` | Steam bağlantısı, oda, davet, arkadaş listesi |
| `SteamTransport.cs` | Netcode paketlerini Steam üzerinden taşır |
| `Hud.cs` | menü ve oyun içi arayüz |

Kapıları ve koltukları sunucu onaylar. Araba fiziğini şoför koltuğundaki oyuncunun bilgisayarı hesaplar.

## Steam uygulama numarası

Oyun şimdilik Valve'ın herkese açık test numarası 480 ile çalışır; Steam'de "Spacewar" görünür. Steamworks'ten kendi numaranı alınca:

1. `SteamRoom.cs` içindeki `AppId` değerini değiştir.
2. Proje klasöründe `steam_appid.txt` varsa içindeki 480'i de değiştir (Steamworks.NET oluşturur, git'e girmez).

480 ile Steam sohbetindeki davete tıklamak kapalı oyunu açamaz, Spacewar'ı açar. Kendi numaranla oyun açılıp doğrudan odaya girer.

## Modelleri değiştirmek

Modeller `ArtSource/*.py` ile Blender 4.4'te üretilir:

```
blender -b -P ArtSource/car.py
```

Sonra Unity'de **Yola Çık > Sahneyi ve prefabları yeniden oluştur**. Bu komut `Drive.unity` sahnesinin ve `Prefabs/` klasörünün üzerine yazar.

Yüzey dokularını `ArtSource/textures.py` üretir. Bir parçanın yüzeyi malzeme adının sonuna yazılır: `cream@ceramic`. Yüzeylerin listesi `ArtSource/lib.py` içindeki `SURFACES`.

Uzaktaki modelleri Unity kendisi sadeleştirir (Mesh LOD), çimler 95 metreden sonra çizilmez. İkisi de `GameBuilder.cs` içinde ayarlıdır.

Karakterin paytak yürüyüşü `PlayerBody.cs` içindeki **Tip**, **Shift** ve **Belly** değerleridir. **ViewFollows** oyuncunun kendi görüşünün ne kadar sallandığını belirler.

Sesleri `ArtSource/sounds.py` aynı şekilde üretir. Gerçek kayıt kullanmak için `Art/Sounds` içindeki WAV dosyasını değiştir; motor kaydının devrini `GameBuilder.cs` içindeki `CarSounds` satırına yaz.

Yolun çukurları, tümsekleri ve suları `ArtSource/world.py` içindeki "road surface" bölümündedir.

## Test

`Tools/unity.sh BuildTest`, ardından `Tools/playtest.sh <klasör>` (4 kişi) veya `Tools/playtest.sh <klasör> solo`.
`drive` sürüşü ölçer: vites, tutunma, kayma, ses. `road` bozuk yolu, kamera hareketini ve iki kişiyle çarpmayı dener. `feel` marşı, dolu arabayı ve sanal bir gamepad'i dener. `car` koltuklardan görüşü, bagajı, teker değişimini ve motor tamirini dener. `goods` eşyaları, benzinliği ve yakıtı, `rescue` iki kişiyle bayılma ve yardımlaşmayı dener.
`walk` karakterin yürüyüşünü çeker ve görüşün ne kadar sallandığını ölçer. `bench` dört sabit görüntüde bir karenin maliyetini, `sweep` grafik ayarlarının tek tek etkisini ölçer; bu ikisini tek başına çalıştır.
`steam` aynı 4 kişilik testi Steam soketleriyle yapar, `steamroom` gerçek bir Steam odası açıp kapatır (ikisi için Steam açık olmalı).

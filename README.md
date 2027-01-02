# Yola Çık

4 kişilik co-op kamyonculuk prototipi: biri sürer, ötekiler kasada yükü tutar. Unity 6000.3.10f1, URP, Netcode for GameObjects 2.14.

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
| E | kapı, koltuk, kasa, alet dolabı, eşya al; basılı tut: doldur, kaldır, tamir, tuvalet | kapı, inme |
| 1-6, tekerlek | eşya seç | eşya seç |
| Sol tık | ye, iç, arkadaşına ver | ye, iç |
| G / B | eşyayı at / çantayı bırak | camdan at |
| Boşluk | zıpla, basılı tutunca daha yükseğe; kasaya doğru yürürken kasaya çık | el freni |
| F | | motoru çalıştır, durdur |
| Shift / R | koş | R: kamyonu düzelt |
| Tab | ustalık haritası | ustalık haritası |

**Gamepad** takılıysa kendiliğinden çalışır, ekrandaki tuş adları da ona göre değişir (Xbox adlarıyla):

| Tuş | Yaya | Şoför |
|---|---|---|
| Sol / sağ çubuk | yürü (bas: koş) / bak | direksiyon / bak |
| RT, LT | | gaz, fren ve geri |
| X | E tuşu, basılı da tutulur | E tuşu |
| A / Y | zıpla / | el freni / motor |
| B, LB RB | kullan, eşya seç | kullan, eşya seç |
| Yön tuşları | aşağı: eşyayı at, sol: çantayı bırak | aşağı: camdan at, yukarı: arabayı düzelt |
| Start / Görünüm | menü / ustalık haritası | menü / ustalık haritası |

Binmek: kapıya E, koltuğa E, kapıya tekrar E. İnmek: kapıya E, açık boşluğa bakıp E. Kabinde iki koltuk var, ötekiler kasaya biner.

Kasaya çıkmak: yanından ya da arkasından kasaya doğru yürürken zıpla. Ellerinde yük varken yalnızca açık kapaktan çıkılır. İnmek: ellerin boşken kenara ya da kapalı kapağa doğru yürürken zıpla, üstünden aşağı atlarsın. Kapak açıkken arkadan yürüyerek de inersin.

| Tuş | Kasada |
|---|---|
| E basılı | baktığın yükü tut; tutarken fareyle kaymanın tersine it |
| Sol tık | yükü kaldır |
| Fare, R, E | elinde yük varken: yerini seç, çevir (fare tekerleği ya da gamepad'de LB RB de olur), koy |
| F | kayışla bağla, gevşeyen kayışı sık, çöz |
| E (arkada) | kapağı aç, kapat |
| Boşluk | zıpla; kenara doğru yürürken üstünden aşağı atla |

## Ticaret

Para nakittir ve ekranda yazmaz: elde duran bir destedir, üstündeki kuşakta kaç lira olduğu yazar, para arttıkça deste kalınlaşır. Yolculuğun başında kamyonun arkasında 100 lira durur. Cepte bir yer tutar, atılabilir, düşebilir, arkadaşa verilebilir; iki deste bir araya gelince birleşir. Alışverişi cebinde parası olan yapar, satınca para satanın eline geçer. Cepleri doluysa tezgâhta kalır.

Para kazanmanın iki yolu var:

- **Al, sat:** her yer bazı malları ucuza satar, bazılarına iyi para verir. Malı al, başka yere götür, tezgâhta sat. Ne kadar sağlam gelirse o kadar para eder. Aldığın yere geri verirsen paranın bir kısmını alırsın.
- **Emanet:** panodaki ilanlardan iş al. Mal başkasınındır, para istemez, ücreti azdır. Mallar panonun önündeki yükleme yerinde belirir, üstlerinde etiket olur. Her parçanın ücreti teslim edince ödenir. Panodaki ilanda E'yi basılı tutarsan işten vazgeçersin.

| Yer | Ne satar | Neye iyi para verir |
|---|---|---|
| Köy | karpuz, yumurta | buzdolabı |
| Benzinlik | buzdolabı, yemek, alet, yakıt | karpuz, yumurta |
| Kasaba | buzdolabı (en ucuzu) | karpuz, yumurta |
| Çiftlik | karpuz (en ucuzu), yumurta | buzdolabı |
| Yayla | hiçbir şey | hepsine iyi para verir ama yolu dik ve bozuktur |

**Pano** fiyatları gösterir: **AL** senin ödeyeceğin, **SAT** senin alacağın, **EN İYİ YER** o malın şu sıra en çok nerede para ettiği. Son sütun biraz eskidir ve yuvarlanmıştır.

- Fiyatlar 80 saniyede bir değişir. Pano yükseleni ve düşeni okla gösterir.
- Aynı maldan art arda satınca fiyatı düşer, birkaç dakikada toparlanır. Karışık yük daha çok kazandırır.
- Benzin, yemek ve alet de paralıdır. Para yetmezse eksiği **veresiye** yazılır, yani kimse yolda kalmaz. Borç panonun altında yazar ve sonraki satıştan kendiliğinden düşer. Satılık mal yalnızca peşin alınır.

Emanetin ücreti yol uzadıkça artar. Hangi yerin neye ne verdiği `Places.cs` içindeki `Kinds` listesidir. Fiyatların davranışı `Trade.cs`, ilanlar `Freight.cs`, malların ve eşyaların fiyatı `Items.cs` içindedir.

## Ustalıklar

Yaptığın işte ustalaşırsın. **Tab** ustalık haritasını açar, Esc menüsünde de düğmesi var. Kamyondan dört yol çıkar, her yol bir dal, her durak bir ustalıktır. Durağın üstüne gelince ne işe yaradığı yazar, parlayan durağa tıklayınca öğrenirsin. Tabeladaki çubuk o dalda ne kadar ilerlediğini, yanındaki sayı kaç ustalık seçebileceğini gösterir. Bir dalda ilerledikçe oradan bir ustalık seçme hakkı kazanırsın. İlk ustalık öbürlerinin yolunu açar.

| Dal | Nasıl ilerler | Ustalıklar |
|---|---|---|
| Sürücü | kamyonu sürdükçe, kasada mal varken iki kat | Ağır ayak, Hızlı vites, Yük gözeten, Az yakar, Usta direksiyon |
| Esnaf | mal sattıkça, emanet teslim ettikçe | Göz kararı, Pazarlık, Kulağı delik, Sıkı satıcı, Sözü geçer |
| Hamal | yolda yük tuttukça, mal taşıdıkça | Sağlam tutuş, Kuvvetli sırt, Düğüm ustası, Sarsılmaz, Giderken bağlamak |
| Usta | tamir ettikçe, teker değiştirdikçe, benzin doldurdukça | Eli çabuk, Tutumlu takım, Sağlam lastik, Yama, Motor kulağı |

Sürücü ustalıkları sen direksiyondayken, **Sağlam lastik** ile **Motor kulağı** sen kamyonda olduğun sürece işler. Ötekiler senin yaptığın işi etkiler.

Ustalıklar oyuncunundur, yolculuğun değil: her oyuncunun kendi bilgisayarında `ustalik.json` dosyasında durur ve arkadaşının oyununa da seninle gelir. Etkileri ve ne kadar çabuk ilerlendiği `Skills.cs` dosyasının başındaki sayılardır.

## Harita

Her yeni yolculuk yeni bir haritada başlar ve haritanın sonu yoktur. Köyler, yollar, tepeler ve ağaçlar bir sayıdan (tohum) hesaplanır. Aynı sayı her bilgisayarda aynı haritayı verir, bu yüzden harita dosyası yoktur ve arkadaşlara yalnızca bu sayı gider.

- **Yerler:** her 2 km'lik karede bir köy, benzinlik, kasaba, çiftlik ya da yayla vardır, adları da haritayla gelir. Yollar hepsini birbirine bağlar. Ana yol geniştir, yaylalara dar ve bozuk bir yol çıkar. Yol ayrımlarındaki tabelalar hangi yolun nereye gittiğini yazar.
- **Zemin** 200 metrelik karelerdir. Siz ilerlerken arkada hesaplanır, geride kalanlar silinir (`Land.cs`).
- **Sis** 540 metrede her şeyi kapatır, zeminin oluştuğu görünmez.
- **Titreme olmasın diye** oyuncu ortadan 600 metre uzaklaşınca bütün dünya geri kaydırılır ve oyuncu yine ortada olur (`Origin.cs`). Bunu her bilgisayar kendisi için yapar. Bu yüzden ağdan geçen ve kaydedilen konumlar `Vector3` değil `WorldPoint` olmalıdır. Konum hatırlayan bir kod yazarsan `Origin.Moved` olayında onu da kaydır.

Haritanın kuralları (yerlerin sıklığı, yolların eğimi ve kıvrımı, çukurlar) `Country.cs` içindedir. Değiştirdikten sonra `Tools/unity.sh Survey` 48 haritayı denetler ve ikisini `Logs/country_1.png` ile `Logs/country_2.png` olarak çizer.

## Kayıt

Yolculuk, oyunu kuran kişinin bilgisayarında 30 saniyede bir ve çıkarken kendiliğinden kaydedilir. Ana menüde **Yolculuğa devam et** ile sürer. Para, fiyatlar, işler, kamyonun yeri, hasarı, benzini ve içindekiler saklanır. Oyuncuların cebindekiler sonraki açılışta kamyonun arkasında yerde durur. Devrilmiş kamyon yolda, tekerlerinin üstünde başlar. Haritanın yalnızca tohumu saklanır. Eski, sabit haritadan kalan kayıtlar yeni bir haritada, köyde başlar; para ve eşyalar durur.

Dosya: `%USERPROFILE%\AppData\LocalLow\DefaultCompany\Foodish\yolculuk.json` (Unity'deki şirket ve ürün adı değişirse klasör de değişir). **Yeni yolculuk** eskisini silmez, `yolculuk_eski.json` adıyla kenara koyar.

## Yük taşımak

1. Malı kamyonun arkasına götür. Kapağı aç, malın duracağı yere bak, **Kasaya yükle**.
2. Malı satacağın yere sür.
3. Malı tezgâha götür.

- **Yük** frende, virajda ve çukurda kayar. Buzdolabı devrilir. Kapak açıksa mallar yola düşer; durup geri alabilirsin.
- **Yer seçmek:** saydam önizleme malın tam nereye konacağını gösterir. Yer doluysa kırmızı olur. Başka mala değdirirsen bitişik durur. Mallar üst üste konmaz. Yerden kasanın yarısına kadar uzanılır, daha önü için kasaya çık.
- **Buzdolabı** kucağa sığmaz, kayışlarla sırtta taşınır. Kabine onunla binilmez.
- **Tutmak:** ortadaki halkada top kenara kaçar, fareyle geri it. Top halkadan çıkarsa yük elinden kayar. Aynı yükü iki kişi tutarsa kolaylaşır.
- **Kayış:** üç tane var. Kamyon dururken bağlanır, sert sürüşte gevşer, yolda sıkılabilir. Az kişiyle oynarken işe yarar.
- Malların ağırlığı, kayması ve dayanıklılığı `Items.cs`, kasanın davranışı `CarCargo.cs`, tutma hissi `BedRider.cs` içindedir.

## Sürüş

- **Zemin:** toprak yol sıkı tutar. Yolun kenarı gevşektir, çimen kaydırır ve yavaşlatır.
- **Arkadan itiş:** virajda gaza yüklenince arka açılır. Direksiyon kaymaya kendiliğinden biraz karşılık verir, gazı bırakmak arabayı toplar. Bu yardım 65 km/sa üstünde azalır.
- **Yol:** düz bölümlerin arasında çukurlar, tümsekler ve çamurlu su birikintileri vardır.
- **Çarpma:** herkes duyar ve sarsılır. Sert çarpmada yolcuların elindeki eşya fırlar.
- **Vites** otomatiktir: 4 ileri, 1 geri. Motor 3.000 devre yaklaşınca vites büyür. Her değişimde şoförün eli vites kolunu öbür yana atar, kol orada kalır; sol ayağı da debriyaja basar. Yavaşlarken vites ne kadar düşerse düşsün bunu bir kez yapar. Gaz ve fren tuşa basınca kademeli artar.
- **Marş:** F'ye bas ya da gaza bas. Motor yaklaşık 1 saniyede çalışır, hasarlıysa daha geç. Sert çarpmada stop eder, şoför inince kapanır.
- **Gösterge paneli** direksiyonun arkasındadır, ekranda ayrıca hız yazmaz. Soldaki kadran devri (×1000), sağdaki hızı, üstteki küçük kadran benzini gösterir; depo %15'in altına inince pompa işareti yanar. Direksiyondayken çanta ekranda görünmez. Ortadaki küçük kamyon resminde açık kalan kapı, kasa kapağı ve alet dolabı kırmızı yanar.
- **Kabin süsleri** (tespih, koku, tül, kafası sallanan köpek) kamyonun hareketine göre sallanır. Ayarları `GameBuilder.cs` içinde `Decor` bölümündedir.
- **Son 1,5 litrede** motor öksürür ve tekler, benzin bitince durur.
- **Ağırlık:** yolcular (85 kg), bagaj ve benzin arabayı ağırlaştırır. Dolu araba yavaş hızlanır, geç durur, virajda daha çok yatar ve daha az döner. 150 kg üstü yük ekranın sağ altında yazar.

## Hasar ve tamir

- **Çarpma** motoru zayıflatır, direksiyonu bir yana çektirir, kaportayı ezer. Yarının altına düşen motor duman çıkarır ve tekler. Harap motor bile çalışır, yalnızca çok yavaştır.
- **Lastikler** çukura hızlı girince ve yakın çarpmalarda yıpranır, sonunda patlar. Patlak lastik arabayı yavaşlatır ve o yana çeker. Neyin bozuk olduğu ekranın sağ altında yazar.
- **Teker değiştirmek:** arabayı durdur, alet dolabından krikoyu al, tekerin başında E'yi basılı tut. Sonra tekeri sök, yere bırak, yedeği kabinin arkasından getir, tak ve krikoyu geri al. Araba krikodayken gitmez.
- **Motoru onarmak:** cebinde tamir takımı varken kaputun önünde E'yi basılı tut. Takım 3 kez kullanılır; motoru, direksiyonu ve kaportayı birlikte düzeltir.
- **Alet dolabı:** sağda, kasanın altında. E ile aç. 2 bidon ve 6 küçük eşya sığar. Elindekini koymak için boş yere, almak için eşyaya bak. Kapatmak için kapağa bak. Dolap açıkken sert çarparsan bir eşya düşer. İki yedek teker kabinin arkasında durur.

Yolculuğa yedek teker, bidon, kriko ve tamir takımıyla çıkılır. Benzinlikte yenileri vardır. Hasar ayarları `CarDamage.cs` içindedir.

Sürüş ayarları `Car.cs` (**Feel**, **Grip**, **Help in a slide**) ve `Engine.cs` içindedir. Değiştirince `Tools/playtest.sh <klasör> drive` hızlanma, fren ve kayma açılarını ölçer.

Tuşların listesi Esc menüsündedir. Oradaki **Kamera hareketi** ayarı baş hareketini ve sarsıntıyı azaltır ya da kapatır. **Ses** ve gamepad takılıyken **Titreşim** de oradadır.

## Hayatta kalmak

- **Tokluk ve su** ekranda iki küçük resimdir: but ve damla. Azaldıkça yukarıdan boşalır, azalınca belirginleşir. Tuvalet kâğıdı resmi yalnızca sıkışınca çıkar.
- **Tokluk ve su** azalır. Biri biterse bayılırsın. Arkadaşın **ilk yardım çantasıyla** 90 saniye içinde kaldırabilir. Kimse gelmezse ölürsün: eşyaların olduğun yerde kalır, kamyonun yanında uyanırsın. Ayakta kimse yoksa bu 8 saniye sürer.
- **Tuvalet** yedikçe ve içtikçe dolar. Benzinlikteki WC'yi ya da bir çalıyı kullan. Çalıda tuvalet kâğıdın yoksa veya altına kaçırırsan kötü kokarsın; çeşmede yıkanırsın.
- **Eşya:** 2 cebin var. Sırt çantası 4 yer daha açar, bırakılınca içindekiler onunla kalır.
- **Benzin:** bidonu alet dolabından al, soldaki depo kapağında E'yi basılı tut. Boş bidonu benzinlikteki pompada doldur.

Yolculuk köyde başlar. Benzinliğin rafları 90 saniyede, mallar 45 saniyede bir yenilenir.

Süreler `Player` prefabındaki **Needs**, yakıt `Car` prefabındaki **Fuel**, yiyecek değerleri `Items.cs` içinde ayarlanır. Prefablar yeniden oluşturulunca Inspector değişiklikleri silinir; kalıcı değişikliği kodda yap.

## Renkler

Tek kaynak: [Lost Century](https://lospec.com/palette-list/lost-century) (SurrealEmber, 16 renk) ve bu renklerin açık/koyu tonları.
Yeni renk eklerken `Scripts/Palette.cs` (kod), `UI/Theme.uss` (arayüz) veya `ArtSource/lib.py` (modeller) içinden seç.

Modellerin rengi köşe renklerindedir; açık-koyu geçişi, kenar parlaması ve köşe gölgeleri Blender'da bu renklere işlenir. Kumaş, tahta, metal gibi yüzeylerin dokusu ortak iki resimden gelir (`Art/Surfaces_Mask.png`, `Art/Surfaces_Normal.png`). Hepsini tek shader çizer: `Shaders/Stylized.shader`; zemininki `StylizedGround.shader`.

## Kod

| Dosya | Görevi |
|---|---|
| `Player.cs` | yürüme, bakış, E etkileşimi, koltuk |
| `PlayerBody.cs` | vücut pozu: yürüyüş, oturma, eller direksiyonda ve viteste, sırtta yük, ayaklar pedalda ve debriyajda |
| `Car.cs` | kapılar, araba fiziği ve sürüş ayarları (Inspector'da "Feel", "Grip") |
| `Engine.cs` | motor devri, tork ve otomatik vites |
| `CabDecor.cs` | kabinde sallanan süsler |
| `CarCargo.cs` | kasadaki yük: kayma, devrilme, düşme, kayışlar |
| `BedRider.cs` | kasada yürümek, yükü tutmak, koymak, bağlamak |
| `Trade.cs` | fiyatlar, alış ve satış, veresiye |
| `Freight.cs` | panodaki ilanlar, emanet mallar |
| `Board.cs` | panonun yazıları |
| `Skills.cs`, `SkillBook.cs` | ustalıklar, etkileri ve kaydı; harita ekranı |
| `SaveGame.cs` | yolculuğu kaydetmek ve sürdürmek |
| `CarLoad.cs` | yolcuların, eşyaların ve benzinin ağırlığı, ağırlık merkezi |
| `CarEffects.cs` | motor, marş, lastik, tümsek ve çarpma sesi, toz, egzoz, su sıçraması |
| `GameInput.cs`, `Rumble.cs` | klavye, fare ve gamepad; gamepad titreşimi |
| `CarCrash.cs` | çarpmanın şiddeti, elden fırlayan ve dolaptan düşen eşyalar |
| `CarDamage.cs` | motor, direksiyon, lastik ve kaporta hasarı, duman |
| `WalkFeel.cs` | yürürken adımla inip kalkan görüş, zıplayınca diz kırma, koşarken genişleyen görüş |
| `CameraFeel.cs` | arabadayken baş hareketi, sarsıntı, hızla genişleyen görüş |
| `Atmosphere.cs` | vadideki pusun rengi ve yüksekliği |
| `Options.cs` | oyuncunun ses ve kamera ayarı |
| `Country.cs` | haritanın planı: tohumdan yerler, adları, yollar, çukurlar |
| `Land.cs`, `LandJobs.cs` | zeminin kareleri: arkada hesaplamak, koymak, silmek; ağaçlar, çim |
| `Origin.cs` | dünyayı ortaya geri kaydırmak; her bilgisayarda aynı olan konum (`WorldPoint`) |
| `Places.cs` | yaklaşılan yerler, numaraları ve fiyat huyları |
| `Settlement.cs`, `Signpost.cs` | bir yerin binaları ve tezgâhları; yön tabelaları |
| `PlayerSync.cs` | yürüyen oyuncunun yerini ötekilere aktarır |
| `RoadPath.cs` | yolların ve su birikintilerinin yeri, zeminin ne kadar gevşek olduğu |
| `CarSync.cs` | arabanın hareketini, pedalları ve motor devrini yolculara akıcı biçimde aktarır |
| `Item.cs`, `Items.cs` | eşyanın nerede olduğu, düşmesi; eşya türleri ve değerleri |
| `Inventory.cs` | cepler, çanta, alma, atma, kullanma |
| `Needs.cs` | açlık, susuzluk, tuvalet, bayılma |
| `Station.cs` | yerlerin rafları ve tezgâhları, başlangıç eşyaları |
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
blender -b -P ArtSource/truck.py
```

Sonra Unity'de **Yola Çık > Sahneyi ve prefabları yeniden oluştur**. Bu komut `Drive.unity` sahnesinin ve `Prefabs/` klasörünün üzerine yazar.

Yakından bakılan modeller (kamyon, binalar, eşyalar) `finer()` ile daha yuvarlak ve ayrıntılı üretilir. Arazi ve ağaçlar bilerek sade bırakılır. Cıvata, perçin, taş duvar ve kiremit gibi ortak parçalar `lib.py`; çatı, pencere, kapı, tezgâh ve tabela gibi bina parçaları `build.py` içindedir. Yerleşimler `village.py`, `station.py`, `town.py`, `farm.py`, `pasture.py`; yol kenarındaki evler `houses.py` ile üretilir.

Ustalık haritasının ikonlarını, şekillerini ve kâğıdını `node ArtSource/skillmap.js` çizer (Edge ya da Chrome ister). Sonra `Tools/unity.sh BuildAll` çalıştırılır. Durakların yerleri `SkillBook.cs` dosyasının başındadır.

Yüzey dokularını `ArtSource/textures.py` üretir. Bir parçanın yüzeyi malzeme adının sonuna yazılır: `cream@ceramic`. Yüzeylerin listesi `ArtSource/lib.py` içindeki `SURFACES`.

Yıpranmış kenarları ve kiri de Blender hesaplar, modelin ikinci doku koordinatına yazar; `Stylized.hlsl` boyar. Ne kadar kirli olacağı her betiğin `style(dirt=...)` değeridir, hangi yüzeyin ne kadar yıprandığı `lib.py` içindeki `WEARS` ve `SOILS`.

Uzaktaki modelleri Unity kendisi sadeleştirir (Mesh LOD), binaların ince parçaları 140, çimler 95 metreden sonra çizilmez. Sadeleştirmenin nerede duracağı `ModelLods.cs` içindedir, yoksa küçük parçalar (yumurtalar gibi) uzaktan kaybolur.

Karakterin paytak yürüyüşü `PlayerBody.cs` içindeki **Tip**, **Shift** ve **Belly** değerleridir. Oyuncunun kendi görüşünün adımlarla ne kadar sallandığı `WalkFeel.cs` içindedir, Esc menüsündeki **Kamera hareketi** onu da azaltır.

Sesleri `ArtSource/sounds.py` aynı şekilde üretir. Gerçek kayıt kullanmak için `Art/Sounds` içindeki WAV dosyasını değiştir; motor kaydının devrini `GameBuilder.cs` içindeki `CarSounds` satırına yaz.

Yolun çukurları, tümsekleri ve suları `Country.cs` içindeki `Dress` bölümündedir.

## Test

`Tools/unity.sh BuildTest`, ardından `Tools/playtest.sh <klasör>` (4 kişi) veya `Tools/playtest.sh <klasör> solo`.
`drive` sürüşü ölçer: vites, tutunma, kayma, ses. `road` bozuk yolu, kamera hareketini ve iki kişiyle çarpmayı dener. `feel` marşı, dolu arabayı ve sanal bir gamepad'i dener. `car` koltuklardan görüşü, alet dolabını, teker değişimini ve motor tamirini dener. `bed` yüklemeyi, tutmayı, bağlamayı, üç hızda yükün halini ve başka bilgisayardaki birinin tutmasını dener. `hands` bunun kısasıdır: şoförün elleri, vites, gösterge paneli, sallanan süsler, sırtta buzdolabı ve yer seçmek. `trade` fiyatları, alışverişi, emanet işleri, kaydı ve aynı anda iki kişinin alışverişini dener. `land` her tür yeri çeker, dünya kayarken sarsıntı olup olmadığını ölçer, yaylaya yüklü çıkıp iner, uzakta kaydedip sürdürür ve kilometrelerce ayrı iki oyuncuyu dener. `flight` saatte 150 km ile kilometrelerce gider ve zeminin zamanında gelip gelmediğini ölçer; tek başına çalıştır. Testler hep aynı haritada oynar; başka harita için komutun önüne `SEED=7` yaz. `goods` eşyaları, benzinliği ve yakıtı, `rescue` iki kişiyle bayılma ve yardımlaşmayı dener.
`walk` karakterin yürüyüşünü çeker ve görüşün ne kadar sallandığını ölçer. `bench` altı sabit görüntüde bir karenin maliyetini, `sweep` grafik ayarlarının tek tek etkisini ölçer; bu ikisini tek başına çalıştır.
`steam` aynı 4 kişilik testi Steam soketleriyle yapar, `steamroom` gerçek bir Steam odası açıp kapatır (ikisi için Steam açık olmalı).

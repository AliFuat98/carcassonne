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
| E | kapı, koltuk | kapı, inme |
| Boşluk | zıpla | el freni |
| Shift / R | koş | R: arabayı düzelt |

Binmek: kapıya E, koltuğa E, kapıya tekrar E. İnmek: kapıya E, açık boşluğa bakıp E.

## Renkler

Tek kaynak: [Lost Century](https://lospec.com/palette-list/lost-century) (SurrealEmber, 16 renk) ve bu renklerin açık/koyu tonları.
Yeni renk eklerken `Scripts/Palette.cs` (kod), `UI/Theme.uss` (arayüz) veya `ArtSource/lib.py` (modeller) içinden seç.

## Kod

| Dosya | Görevi |
|---|---|
| `Player.cs` | yürüme, bakış, E etkileşimi, koltuk |
| `PlayerBody.cs` | vücut pozu: yürüyüş, oturma, eller direksiyonda, ayaklar pedalda |
| `Car.cs` | kapılar, araba fiziği ve sürüş ayarları (Inspector'da "Feel") |
| `CarSync.cs` | arabanın hareketini yolculara akıcı biçimde aktarır |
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

## Test

`Tools/unity.sh BuildTest`, ardından `Tools/playtest.sh <klasör>` (4 kişi) veya `Tools/playtest.sh <klasör> solo`.
`steam` aynı 4 kişilik testi Steam soketleriyle yapar, `steamroom` gerçek bir Steam odası açıp kapatır (ikisi için Steam açık olmalı).

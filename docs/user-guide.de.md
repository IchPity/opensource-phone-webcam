# Anleitung

[In English](user-guide.md)

Du richtest alles einmal ein, das dauert etwa fünf Minuten. Danach schaltest du nur noch die App auf dem Handy ein.

## Was du brauchst

- Einen PC mit **Windows 11** und einem Prozessor von Intel oder AMD. Unter Windows 10 lässt sich eine Kamera nicht ohne Treiber hinzufügen, und PCs mit ARM-Prozessor, zum Beispiel Snapdragon, gehen noch nicht.
- Ein Handy mit **Android 8 oder neuer**.
- Ein USB-Kabel, das Daten überträgt, oder ein WLAN, in dem beide Geräte sind. Manche Kabel laden nur.

## 1. Das Programm auf dem PC installieren

1. Lade die Datei mit der Endung `.msi` von der [Download-Seite](https://github.com/IchPity/opensource-phone-webcam/releases/latest) und öffne sie.
2. Vielleicht meldet Windows **Der Computer wurde durch Windows geschützt**. Das passiert bei jedem Programm, das noch wenige geladen haben und das kein bezahltes Zertifikat hat. Klicke auf **Weitere Informationen** und dann auf **Trotzdem ausführen**.
3. Folge den Schritten. Windows fragt, ob das Programm Änderungen vornehmen darf, denn eine Kamera wird für den ganzen PC eingerichtet.

## 2. Die App auf dem Handy installieren

1. Starte **OpenSource Phone Webcam** auf dem PC und klicke auf **Handy einrichten**. Du siehst einen QR-Code.
2. Scanne ihn mit der Kamera des Handys. Die Download-Seite öffnet sich. Lade dort die Datei mit der Endung `.apk` und öffne sie.
3. Android fragt, ob dein Browser Apps installieren darf. Erlaube es: Die App gibt es nicht im Play Store.

Will Android die App nicht installieren, weil ihr Entwickler nicht bestätigt ist, schau unter [Hilfe](#android-installiert-die-app-nicht).

## 3. Verbinden

Das Programm auf dem PC führt dich durch beide Wege.

| | Mit Kabel | Über WLAN |
|---|---|---|
| Gut für | Einen festen Platz und das zuverlässigste Bild | Ein Handy, das frei stehen soll |
| Einrichten | Einmal eine Einstellung am Handy | Einmal einen QR-Code scannen |
| Akku | Lädt | Wird bei langen Anrufen leer |

**Mit Kabel:** Das Handy braucht eine Einstellung namens *USB-Debugging*. Die App auf dem Handy zeigt dir, wo sie ist: Seite **PC**, **Zeig mir wie**. Wenn du das Kabel ansteckst, fragt das Handy **USB-Debugging zulassen?**. Tippe auf **Zulassen**. Das Programm auf dem PC braucht außerdem ein kleines Werkzeug von Google namens *adb*. Es lädt es herunter, nachdem es dich gefragt hat.

**Über WLAN:** Schalte auf dem Handy auf der Seite **PC** den Punkt **WLAN erlauben** ein, tippe auf **QR-Code scannen** und halte das Handy vor den Code auf dem PC.

Zeigen beide Geräte eine Zahl, vergleiche sie. Erlaube die Verbindung nur, wenn die Zahlen gleich sind.

## 4. In deinen Programmen benutzen

Öffne die Videoeinstellungen von Teams, Zoom, OBS oder deinem Browser und wähle diese Kamera:

> **OpenSource Phone Webcam (Windows Virtual Camera)**

Den Text in Klammern fügt Windows hinzu. War ein Programm während der Installation schon offen, beende es ganz und starte es neu.

Das Handy schaltet seine Kamera nur ein, solange ein Programm sie benutzt oder du das Bild auf dem PC siehst. Ist kein Handy verbunden, zeigen die Programme ein Standbild, auf dem das steht.

## 5. Das Handy als Mikrofon benutzen

Das ist freiwillig. Das Bild geht auch ohne.

Windows nimmt ein Mikrofon nur von einem Treiber an. Wir benutzen **VB-CABLE** von VB-Audio ([www.vb-cable.com](https://www.vb-cable.com)). Es gehört nicht zu diesem Projekt. Es ist Donationware, jeder Beitrag ist willkommen: zu Hause kostenlos, in der Arbeit braucht man eine Lizenz.

1. Klicke im Programm auf dem PC auf **Mikrofon einrichten**. Es lädt den Treiber vom Hersteller und startet dessen Installation. Windows fragt, ob sie Änderungen vornehmen darf.
2. Klicke dort auf **Install Driver** und starte den PC neu, wenn du dazu aufgefordert wirst.
3. Schalte in der App auf dem Handy das **Mikrofon** ein. Das kann niemand sonst, auch dein PC nicht.
4. Wähle in deinem Videoprogramm dieses Mikrofon:

> **CABLE Output (VB-Audio Virtual Cable)**

Hörst du danach nichts mehr vom PC, hat Windows das neue Gerät als Lautsprecher gewählt. Klicke auf das Lautsprecher-Symbol neben der Uhr, dann auf den Pfeil neben der Lautstärke, und wähle wieder deine Lautsprecher.

## Das Handy aufstellen

**Das Handy darf liegen, wie du willst.** Hochkant, quer oder auf dem Kopf: Das Bild auf dem PC bleibt aufrecht. Stell es auf Augenhöhe auf, mit einem Fenster oder einer Lampe vor dir und nicht hinter dir. Die Kameras auf der Rückseite machen ein besseres Bild als die neben dem Bildschirm.

Wie sich das Bild verhält, wählst du auf dem Handy auf der Seite **Lage** oder auf dem PC:

| Einstellung | Was sie macht |
|---|---|
| **Automatisch** | Dreht das Bild mit, wenn du das Handy drehst |
| **Immer gerade** | Hält das Bild auch dann gerade, wenn das Handy schräg lehnt, zum Beispiel an einer Tasse |
| **Fest** | Bleibt bei einer Lage. Nimm das, wenn das Handy flach liegt, zum Beispiel in einem Halter, der auf deinen Schreibtisch hinunterschaut. Dann spürt es nämlich nicht, wo oben ist |

Die Lagen heißen danach, wo die **Ladebuchse** ist. Auf dem Handy sind links und rechts so gemeint, wie du auf seinen Bildschirm schaust. Auf dem PC siehst du das Handy von der anderen Seite, so als würdest du in seine Kamera schauen.

Hat das Bild nicht die richtige Form, entscheidet **Bild einpassen**, was passiert: **Ausfüllen** schneidet die Ränder ab, **Alles zeigen** ergänzt schwarze Ränder, und **Weicher Rand** ergänzt unscharfe.

**Bildschirm abdunkeln** spart Akku, während die Kamera weiterläuft.

## Hilfe

### Das Handy erscheint mit Kabel nicht auf dem PC

- Ist die Webcam in der App auf dem Handy eingeschaltet?
- Zieh das Kabel ab, steck es wieder an und schau aufs Handy: Vielleicht wartet es auf deine Antwort auf **USB-Debugging zulassen?**
- Probiere ein anderes Kabel. Viele Kabel laden nur.
- Einige wenige Handys brauchen unter Windows einen Treiber vom Hersteller. Google hat eine [Liste](https://developer.android.com/studio/run/oem-usb#Drivers).

### Das Handy erscheint über WLAN nicht

- Beide Geräte müssen im selben WLAN sein. Ein Gast-WLAN trennt Geräte oft voneinander, ebenso viele Netze in Schulen, Firmen und Hotels.
- **Dieser PC blockiert die Verbindung** heißt meistens, dass ein VPN läuft. Viele VPN-Programme sperren das lokale Netz. Schalte es kurz aus oder suche in seinen Einstellungen nach etwas wie *Lokales Netzwerk erlauben*. Das Kabel geht immer.
- Klappt nur die Suche nicht, tippe die Adresse ein: Sie steht in der App auf der Seite **PC**, und auf dem PC gibst du sie unter **Handys** ein.

### Programme finden die Kamera nicht, oder sie ist gesperrt

Öffne in Windows **Einstellungen > Datenschutz und Sicherheit > Kamera** und schalte **Kamerazugriff** und **Desktop-Apps den Zugriff auf Ihre Kamera erlauben** ein. Starte das Programm danach neu.

Hat deine Windows-Ausgabe ein **N** im Namen, installiere zuerst das *Media Feature Pack* unter **Einstellungen > System > Optionale Features**.

### Die Kamera ist belegt

- Auf dem **Handy** kann nur eine App die Kamera benutzen. Schließ die andere.
- Auf dem **PC** können mehrere Programme diese Kamera gleichzeitig benutzen.

### Das Bild ruckelt oder kommt zu spät

Nimm das Kabel oder geh näher an den Router. Für Videoanrufe ist HD mit 30 Bildern pro Sekunde richtig. Mehr braucht eine schnellere Verbindung und macht das Handy warm.

### Niemand hört dich

- Ist das Mikrofon in der App auf dem Handy eingeschaltet?
- Ist im Videoprogramm **CABLE Output** als Mikrofon gewählt, und nicht als Lautsprecher?
- Öffne in Windows **Einstellungen > Datenschutz und Sicherheit > Mikrofon** und schalte **Mikrofonzugriff** und **Desktop-Apps den Zugriff auf Ihr Mikrofon erlauben** ein.
- Während eines Anrufs gibt Android das Mikrofon dem Anruf. Danach kommt es von selbst zurück.

### Das Handy wird heiß

Nimm die Hülle ab, leg es nicht in die Sonne und wähle HD mit 30 Bildern pro Sekunde. Wird es zu heiß, macht die Kamera eine Pause und läuft später von selbst weiter.

### Android installiert die App nicht

Ab 2027 installiert Android nur noch Apps von Entwicklern, die sich bei Google registriert haben, außer du erlaubst auch andere. Das ist eine [Einstellung für erfahrene Nutzer](https://developer.android.com/developer-verification) mit einem Tag Wartezeit. Die App lässt sich auch [vom PC aus mit adb installieren](https://developer.android.com/tools/adb#move).

## Aktualisieren und entfernen

**Aktualisieren:** Lade die neuen Dateien und öffne sie wie beim ersten Mal. Alle Einstellungen und gekoppelten Handys bleiben.

**Entfernen:** auf dem PC unter **Einstellungen > Apps > Installierte Apps**. Das löscht auch deine Einstellungen und gekoppelten Handys. Haben andere das Programm mit einem eigenen Windows-Konto auf diesem PC benutzt, bleiben ihre Einstellungen in ihrem Konto im Ordner `%LOCALAPPDATA%\OpenSourcePhoneWebcam`. Der Treiber für das Mikrofon bleibt, weil ihn auch andere Programme benutzen können. Brauchst du ihn nicht mehr, entferne in derselben Liste **VBCABLE, The Virtual Audio Cable**: Seine Installation öffnet sich, klicke dort auf **Remove Driver** und starte den PC neu.

Auf dem Handy deinstallierst du die App wie jede andere. Brauchst du *USB-Debugging* sonst nicht, schalte es wieder aus.

## Etwas anderes geht nicht

[Melde es auf GitHub](https://github.com/IchPity/opensource-phone-webcam/issues), am besten mit dem Modell deines Handys und der Windows-Version. Im Programm auf dem PC zeigt **Einstellungen > Ordner mit Protokollen öffnen** ein Protokoll, das bei der Suche hilft. Es bleibt auf deinem PC, bis du es verschickst. Schau es dir vorher an.

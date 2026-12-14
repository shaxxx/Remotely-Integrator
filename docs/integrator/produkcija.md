# Produkcija: prelazak remote.integrator.hr na .NET 10

Runbook i rezultati za Task 15 (korak 1: server) i Task 16 (korak 2: novi agent za nove instalacije).
Odobrenje korisnika za prelazak: 2026-10-28, nakon izvještaja `staging-krug2.md`.

## 1. Produkcijski build

| Stavka | Vrijednost |
|---|---|
| Verzija | 2026.10.28.1536 |
| Commit | `70ff9e614c34b46c1a78197b88548dd232c4c1e7` |
| Host | `https://remote.integrator.hr` |
| Runtime | .NET 10.0.14 (self-contained, SDK 10.0.403) |
| Izlaz | `C:\build\remotely-net10-prod` |

SHA-256:

```
6592673cbee43ed1c2f49d6cc546d447fcd31580d1e5507a565a8d619a8314bf  Remotely-Agent-x64.zip
7eecb489befc40bc6ef0d68aaf46f8c2ae66d151935f989cc34eed499150b68a  Remotely-Agent-x86.zip
bef88623a444c4b6556ee9005bc6aae8f4ce8501f8c00c369a03a5671738ec16  server.zip
```

Agent paketi iz ovog builda koriste se tek u Task 16 (Tokmak). Server zadržava postojeće pakete u `Content`
(ETag mora ostati jednak, spec P4).


## 2. Osnovica neposredno prije prebacivanja (15:42)

- Uređaja ukupno 1256, online 529, svi s agentom 2021.10.10.1923.
- ETag paketa: x64 `"1d7c3f840097221"`, x86 `"1d7c3f84e574327"`.
- Remote Control zahtjeva u zadnjih 30 min: 2.

## 3. Backup baze

Korisnik je napravio backup i provjeru (`RESTORE VERIFYONLY`): uspješno.

## 4. Deploy

`C:\sites\remotely-net10`: usporedba `Content` 252/252, bez razlike; preflight prebacivanja prošao.

## 5. Prebacivanje

- 2026-10-28 15:42:54: site `Remotely` prebačen na `C:\sites\remotely-net10`.
- Nedostupnost (503) oko 45 s (15:43:03 do 15:43:46); na stagingu je prebacivanje trajalo 4 s.
- 532 greške u `EventLogs` između 15:42:54 i 15:42:58: stari (.NET 5) server je pri gašenju prekinuo veze agenata na `/AgentHub`. Nakon 15:43:30 nema nijedne greške ni upozorenja.
- Stari site ostaje u `C:\sites\remotely` za povratak.

## 6. Brzi testovi

| Provjera | Rezultat |
|---|---|
| ETag x64 / x86 | jednak osnovici; `Cache-Control: no-cache` |
| Online uređaja | 524 (15:44), 526 (15:45), 528 (15:50); osnovica 529 |
| Novi viewer | poslužuje se (K3, K6, R33) |
| Skill `run` | CLOUD, IVICATEST (stari agent), NAPOLEON: OK |
| `/token/token/<IVICATEST>/<token>` | 200 |
| Operativa: status, spajanje, gumb "Remotely" | OK (korisnik) |
| "Integrator podrška" na starom klijentu | OK (korisnik) |
| Remote Control iz weba | OK; `č`/`ć` s fizičke tipkovnice se gube kao i prije (krug 1, odjeljak 4) |
| Greške u logu nakon prebacivanja | 0 |

## 7. Skill recepti (samo čitanje)

- NAPOLEON (Remotely ID `4B9ECE6E-…`): `sql-instances`, `integrator-databases`, `sql-connections` rade; stroj nema SQL Server.
- NAPOLEON se u CEZAR-u vodi pod dva GUID-a (`DC5395D1-…`, `C861A71E-…`), a nijedan nije Remotely ID, pa ga skill po CEZAR GUID-u ne nalazi. To je postojeće stanje podataka, ne posljedica prelaska.
- CLOUD: `sql-instances` i `integrator-databases` rade (MSSQLSERVER 17.0.1000.7).

## 8. Popravci nakon prelaska i novi agent (2026-10-29)

### Uzroci

| Problem | Uzrok | Popravak |
|---|---|---|
| `č`/`ć` s fizičke tipkovnice stižu kao `c`, `đ` kao `d`, `Đ` se gubi | desktop pretvara znak preko `VkKeyScan` u ANSI inačici; na računalima s kodnom stranicom 1252 best-fit (IVICATEST: ACP 1252) | viewer: znakovi izvan ASCII-ja tipkaju se kao tekst; desktop: `VkKeyScan` u Unicode inačici |
| AltGr znakovi (`@ € { } [ ] \ \|`) ne rade, AltGr+V lijepi | desktop ne poznaje `AltGraph`, a `@` dobiva kao Ctrl+Alt+V | viewer: AltGr znakovi kao tekst, `AltGraph` se ne šalje |
| tipka ili klik iza tipkanog teksta se gubi (i "Type Clipboard") | `SendKeys` ostavlja hook na ulaznoj niti, sljedeća radnja padne na promjeni desktopa | desktop: tekst preko `SendInput` na istoj niti; viewer: escape i apsorber i za "Type Clipboard" |
| `ExecuteCommand` vraća 404 nakon 30 s | agent zove `ScriptResultViaApi(requestID)`, server je deklarira s dva argumenta | server bilježi rezultat pri `POST /api/ScriptResults` |
| kartica uređaja u webu pada kad stroj dođe online | kartica se iscrta prije učitavanja korisnika; `GetDeviceGroups(null)` vraćao `null` | `GetDeviceGroups` vraća prazan niz |
| naredbe gube `č`/`ć`/`đ` (ulaz i izlaz) | agent piše/čita u 1252, PowerShell 5.1 u 437 (kodna stranica konzole pri pokretanju) | PowerShell se pokreće u UTF-8 konzoli, CMD uz `chcp 65001`, agent u UTF-8 |

Nije mijenjano: odbijanje "already connected" (štiti od klonova s istim ID-om; agent ponovi za ~90 s), N1, izlazni kod instalera. CMD i dalje ne čita ne-ASCII ulaz (ograničenje cmd-a).

### Koraci

| Vrijeme | Korak |
|---|---|
| 09:00 | IVICATEST: stari agent i svi pokusni ostaci uklonjeni, novi agent 2026.10.29.0852 (isti ID) |
| 09:26 | produkcijski viewer: `InputEventHandlers.js(.map)` zamijenjeni (`*.pre-k37` kopije) |
| 09:32 | server 2026.10.29.0926 (`b129f994`) u `C:\sites\remotely-net10b`, prebacivanje ~40 s; povratak: `C:\sites\remotely-net10` |
| 09:45 | IVICATEST ažuriran na 2026.10.29.0943 (`e6e9fc75`) istim putem kao automatsko ažuriranje |
| 09:50 | `Content`: `Remotely-Win10-x64/x86.zip` = 0943; stari paketi u `C:\deploy\content-2021`; instaler nepromijenjen |

Paketi 0943 (`C:\build\remotely-net10-prod4`):

```
357ea8dea5074412d83b56f4b217c9cf4ca67d74cb29292473a2a75fe736c77c  Remotely-Agent-x64.zip
2efe90545976f2aa1cea7431de99115645dfed68469cfa555bddd843c04b55d9  Remotely-Agent-x86.zip
```

Povratak paketa: kopirati `C:\deploy\content-2021\*.zip` natrag u `Content`; agenti se tada "ažuriraju" na 2021.

### Prvo automatsko ažuriranje (NAPOLEON)

Restart NAPOLEON-a u 09:52 (stari agent 2021, servis "Automatic (Delayed Start)"). Instaler pokrenut 09:54:56, sigurnosna
kopija, novi servis 09:55:10, online s 2026.10.29.0943 u 09:55:17. Isti DeviceID, token ponovno postavljen, `etag.txt` = novi
ETag ("Version is current"), naredbe preko skilla rade, `č ć đ Đ ž` u izlazu ispravni. U 09:55 je na 0943 već 16 uređaja.

### Ažuriranje flote (stanje 10:30)

- 10:0x korisnik zaustavio server (app pool i site); pri ponovnom pokretanju pool je ostao zaustavljen (pokretanje sitea ne
  pokreće pool) pa je IIS vraćao 503 do 10:11.
- Stari agent pri svakom ponovnom spajanju provjerava ažuriranje, pa je nakon povratka servera ~650 agenata odjednom ušlo u red.
  Server pušta 10 preuzimanja istodobno (`MaxConcurrentUpdates`), čekanje u redu ~20 min, ~12-14 ažuriranja u minuti.
  10:30: 248 uređaja na 0943, 401 online na 2021, 0 grešaka.
- Restart servisa dok agent čeka u redu prekida preuzimanje; sljedeći pokušaj može pasti na zaključanom `RemotelyUpdate.zip`,
  nakon čega stari agent 24 h ne pokušava (do sljedećeg restarta servisa). Viđeno na IVICA.

### Remotely ID i machine GUID (NAPOLEON)

Tokmak instalira agent s `-deviceuuid` = MachineGuidId iz Integrator Supporta, ali instalaciju preskače ako je agent već
instaliran. NAPOLEON je imao agent s ID-om `4B9ECE6E-…` (ConnectionInfo iz 01/2024), a support vraća `DC5395D1-…`, pa ga
Operativa (`GET api/Devices/{MachineGuidId}`) nije nalazila. Ažuriranje ID nije mijenjalo (instaler zadržava DeviceID).

Usklađivanje (10:27): `POST /api/devices` (ID = GUID, alias = GUID, grupa Operativa), na stroju `ConnectionInfo.DeviceID = GUID`,
token prazan, restart servisa (SYSTEM zadatak s odgodom 5 s). NAPOLEON online pod `DC5395D1-…` za 4 s; stari zapis `4B9ECE6E-…`
offline (briše ga korisnik u web sučelju). GUID se na stroju čita kao u Tokmaku: named pipe `integrator`, pozdrav
`Integrator Support`, upit `machineguidid` (2 bajta duljine, UTF-16LE).

### Zaostali stari agenti (stanje 11:30-12:00)

Nakon ~515 ažuriranja zastoj: ~145 starih agenata online, a red na serveru prazan. Zaključeno iz koda i logova (klijentski stroj,
IVICA):
- U 10:10 agent pošalje zahtjev za paket, a server ga drži u redu bez ijednog bajta odgovora. Petlja čekanja nema ograničenje
  i ne prati prekid veze.
- NAT ili vatrozid prekine vezu koja predugo miruje. `RemotelyUpdate.zip` ostaje na 0 B.
- Stari agent na odgovor čeka do 6 h (`WebClient` timeout = interval provjere). Zatim ga greška stavlja na 24 h čekanja.
- Server za mrtvu vezu ipak zapiše "Download started" i drži mjesto 3 min. Zato je 696 preuzimanja dalo ~515 ažuriranja.

Oporavak:
- Ponovni start računala ili servisa odmah pokušava ponovo, a red je prazan.
- Kod restarta stari proces visi još ~30 s i drži zip. Prebrz restart zato pada na "file in use", nakon čega slijedi 24 h
  čekanja (IVICA u 10:27).
- Ispravan redoslijed je zaustaviti servis, pričekati ili ugasiti proces, obrisati 0-bajtni zip i pokrenuti servis.
  Tako je IVICA ažurirana u 12:13.

Druga skupina, provjereno na TANJA (OLEANDRA) oko 13:45: agent je u 10:10:39 našao ažuriranje, a preuzimanje
`Remotely_Installer.exe` je u 10:11:00 palo na isteku TCP spajanja, dok se server još dizao. Neuspjeh postavlja
`_lastUpdateFailure` (polje u memoriji, `UpdaterWin.cs`), pa svako ponovno spajanje 24 h preskače ažuriranje ("Skipping
update check due to previous failure"). Agent radi i spaja se normalno. Ažurira se sam sutra oko 10:11, a odmah nakon
restarta servisa ili stroja. U 13:40 je takvih online 24, od toga MLJET-PC na Windows 7, koji očekivano ostaje na starom
agentu.

Restart servisa (SYSTEM zadatak, `agent-restart-update.ps1` kao kod IVICE) na TANJA u 13:45 i na 22 stroja u 13:48-13:52.
Do 14:03 na 0943 je prešlo 11 od 23. Ostali:
- Restart je prošao, ali preuzimanje opet pada na strani klijenta, pa je agent ponovo na 24 h čekanja:
  - SERVER-2025 (Dajana Krmek) i SERVER2023 (DIC): istek TCP spajanja (21 s) pri preuzimanju instalera, iako se agent
    normalno spaja; isto se dogodilo i u 10:10;
  - DESKTOP-3470QS1: "connection was aborted by the software in your host machine" na 106 od 139 MB, kao i u 10:45.

  Test u 15:10 (20 TCP spajanja na 443): s DIC-a (31.45.225.10) 4 od 20 bez odgovora, sa SERVER-2025 (86.33.92.168)
  3 od 20. Prema www.microsoft.com s oba stroja 20 od 20, a s našeg ureda prema nama 20 od 20. Dakle dio novih spajanja
  s tih mreža prema 185.62.75.200 se gubi na putu, a ne na klijentu. Obrazac (svako peto-šesto spajanje, postojeće veze
  rade) odgovara jednoj neispravnoj putanji u ECMP-u kod prijenosnika ili hostinga. Na CLOUD-u nema blokiranja (nema
  inbound block pravila ni servisa za zabranu IP-ova). Agent treba tri nova spajanja zaredom (HEAD, instaler, paket), pa
  ažuriranje na takvim mrežama pada otprilike svaki drugi put. Prijaviti hostingu s ovim brojkama.

  Zaobilaženje, DIC u 15:15: paket i instaler poslani skillom (`posalji`, relay se sam nastavlja) u `C:\Windows\Temp`, pa
  SYSTEM zadatak (`install-0943-local.ps1`) provjeri SHA i pokrene `Remotely_Installer.exe -install -quiet -path <zip>
  -serverurl <Host> -organizationid <OrganizationID>` iz postojećeg `ConnectionInfo.json`, kao updater starog agenta.
  Instaler je završio za 23 s s izlazom 0. Agent je od 15:16 na 0943 pod istim ID-om, s ispravnim `etag.txt`, a
  poslane datoteke su obrisane. Instaler na mreži radi samo HEAD za ETag. Kad taj ne uspije, vraća backup.
  SERVER-2025 je na isti način ažuriran u 15:19. Poziv `run` koji pokreće zadatak tamo je istekao jer agent nije
  uspio vratiti rezultat. Zadatak je ipak radio, pa se stanje provjerava na serveru, a naredba se ne ponavlja.
- Zadatak je prekinut prije prvog retka (0x41306) ili ga nema: SERVIS-PC, DESKTOP-BIAGJVC i PC (Avast), KASAZICARA.
  Vjerojatno antivirus zaustavlja `powershell -ExecutionPolicy Bypass` iz zadatka. U 14:17 je isti restart preko
  `cmd.exe` i `.cmd` datoteke (`agent-restart-cmd.ps1`: `net stop`, čekanje izlaska agenta, `net start`) prošao na
  SERVIS-PC, PC i KASAZICARA, a sva tri su do 14:19 na 0943. DESKTOP-BIAGJVC (OŠ Skalice, Avast) se nakon zaustavljanja
  servisa u 14:17:50 nije vratio ni do 14:27. Vjerojatno je antivirus prekinuo `.cmd` između `net stop` i `net start`, pa
  servis stoji. Vraća ga restart računala (servis je automatski) ili ručno pokretanje servisa "Remotely Service". Restart
  preko `cmd`-a je prvi izbor za sljedeći put, ali ne na strojevima s Avastom.
- DESKTOP-VEIEN4B vraća izlaz bez oznaka naredbe. KNEZ-K1, KORISNIK, KORITPC-01 i NATURA-KASA su bili offline.

U 13:57:03-17 server je javio 36 grešaka "max pool size was reached" na `DeviceHeartbeat`. Dio agenata se odspojio na
~20 s i vratio. Proces sitea se nije restartao (radi od 13:11:19). Uzrok nije utvrđen.

Novi agent (0943) i server imaju isti obrazac (`UpdateDownloader` timeout 6 h). Za sljedeće izdanje agenta server bi trebao
ograničiti čekanje i pratiti prekid zahtjeva.

**Restart servera izbacuje zaglavljene stare agente.** Stari agent se nakon spajanja vraća u `HandleConnection`, gdje čeka
`CheckForUpdates()`, a ta provjera čeka zaglavljeno preuzimanje. Automatsko ponovno spajanje nema. Dok veza traje, agent
radi. Kad se server restarta, agent se ne može ponovno spojiti dok preuzimanje ne završi (vjerojatno 6 h od početka, oko
16:10) ili dok se stroj ili servis ne restartaju. Prebacivanje mapa u 13:11 (ispod) tako je izbacilo 113 starih agenata. Za
sljedeći put: restart servera tek kad nema zaglavljenih starih agenata.

### Preimenovanje mapa sitea (13:11)

- Stari .NET 5 site premješten je iz `C:\sites\remotely` u `C:\sites\remotely.net5`, zajedno s kopijom `token`.
- `C:\sites\remotely` je sada produkcija: kopija `remotely-net10b`, 1399 datoteka s istim vremenima, pa je i ETag paketa
  isti.
- Aplikacija `/token` ostala je u `C:\sites\remotely\token`, kao prije prelaska. Pool `.NET Core` (dijele ga i Identity i
  Operativa web) nije diran.
- Prebacivanje `Switch-RemotelySite.ps1` trajalo je 8 s:
  - ETag x64 `"1dd678249020fb0"` i x86 `"1dd67826113854a"` su nepromijenjeni;
  - `/`, `/RemoteControl` i `/token` vraćaju 200.
- Mape `C:\sites\remotely-net10b` i `C:\sites\remotely-net10` te baza `Remotely_Test` obrisane su isti dan (korisnik).
  Povratak je sada ponovni deploy iz lokalnih paketa: sadašnji build je `C:\build\remotely-net10-prod3`, a jučerašnji
  `C:\build\remotely-net10-prod`. Paketi idu u novu mapu, pa slijedi `Switch-RemotelySite.ps1`. `C:\deploy` je obrisan,
  pa se skripte (`Utilities\Integrator\`) šalju skillom zajedno s paketom. `Content` mora ostati 0943,
  inače se agenti "ažuriraju" natrag. I povratak restarta server.
- Staging (`Remotely-Test`, poolovi, `C:\sites\remotely-test-net10c`, `C:\sites\remotely-test-token`) bez baze ne radi. Za
  sljedeće izdanje agenta radi se iznova iz svježe kopije produkcijske baze.
- Agenti 0943 su se vratili (501 online). 113 zaglavljenih starih agenata nije, vidi gore.

## 9. Tokmak usklađuje Remotely ID (2026-10-29)

Spec `docs/superpowers/specs/2026-10-29-tokmak-remotely-reid-design.md`, plan
`docs/superpowers/plans/2026-10-29-tokmak-remotely-reid.md`.

Tokmak (Halo, interaktivni, `Remotely -i`) sada uspoređuje `DeviceID` iz `ConnectionInfo.json` s MachineGuidId-om. Ako se
razlikuju, ponovno pokreće instaler s `-deviceuuid`/`-devicealias`/`-devicegroup`, kao kod nove instalacije. Server, agent,
instaler i Operativa nisu mijenjani. Za svježu instalaciju Tokmak ne treba nikakvu izmjenu: instaler bez `-path` preuzima
agenta s `/Content`, a tamo je od 09:50 inačica 0943.

Scenariji na TOKMAKTEST-u (Windows ime `DESKTOP-AD5QSGI`, Proxmox):

| Scenarij | Rezultat |
|---|---|
| 1. Svježi stroj, Halo | `60BC4539-BFF3-4769-B428-B993C2D20735` = MachineGuidId, grupa Operativa, alias = ID, 0943, Operativa API 200 |
| 2. Krivi ID `6A0B1413-…`, testni Halo | "ne odgovara … ponovno instaliram", "usklađen", 54 s; uređaj pod `60BC4539-…`, postojeći zapis i grupa zadržani |
| 3. Ponovni testni Halo | Bez instalacije, 13 s, isti proces agenta |
| 4. Krivi ID `4FB89E36-…`, `Tokmak4.exe Remotely -i … -s false` (SYSTEM) | "ne odgovara … ponovno instaliram", "usklađen"; uređaj pod `60BC4539-…`. Exit 1 zbog tokena (ispod) |
| 5. Neuspjeh: krivi ID `8ABC9E12-…`, `remote.integrator.hr` → 127.0.0.1 u hosts, `Remotely -i` | Instaler: backup, preuzimanje odbijeno, "Restoring backup"; stari agent ostao (isti ID, 0943, servis radi, 1107 datoteka); Tokmak: "Usklađivanje Remotely ID-a nije uspjelo". Nakon vraćanja hostsa sljedeći Tokmak uskladio na `60BC4539-…` |

Exit 1 u scenariju 4 postoji i od prije, nije posljedica ove izmjene. `RemotelyCommand` odmah nakon instalacije zove
`UpdateServerToken`, a instaler je token obrisao, pa ide `/token/token/{id}/null`. TokenExtractor za `null` vraća 500 (za
token u obliku GUID-a 200; provjereno s nepostojećim ID-om). `dbo.TokenUpdate` ionako upisuje samo kad je token u bazi
prazan, a server token postavlja pri spajanju agenta. Vjerojatno je isto objašnjenje i za exit 1 u koraku 5 staginga
(`staging-krug2.md`).

Zaostali offline zapisi (testni, briše ih korisnik u web sučelju): `6A0B1413-E82D-4CF2-9E8A-9E3F7E200EA8`,
`4FB89E36-9E1E-4222-AF49-47CE186C9A63`, `8ABC9E12-343F-4D58-9368-3577ACC4D673`.

Check-in i objavu Tokmaka radi korisnik. Izmijenjene datoteke:
- `Integrator.MachineSetup\RemotelyOptions.cs`;
- `Integrator.MachineSetup\Remotely.cs`;
- `Tokmak\Program.cs`;
- `Tokmak\Commands\RemotelyCommand.cs`.

Povratak je prethodna inačica Tokmaka.

## 10. Dohvat rezultata po stroju (2026-12-14)

**Razlog:** u noćnoj kampanji ažuriranja (skill `remotely`, 13./14.12.) 54 stroja su završila kao „nije moguće
potvrditi". Agenti su rezultate predali za nekoliko sekundi. Skill je svaki rezultat tražio u `GET api/ScriptResults`,
cijeloj povijesti organizacije (56-96 MB). Deset istodobnih dohvata trajalo je 24-31 s i prelazilo je rok klijenta od 30 s.

**Izmjena:** `00df2e24`, nova točka `GET api/ScriptResults/Device/{deviceId}?marker=`. Vraća samo redove tog stroja čiji
`ScriptInput` sadrži marker, uz `ApiAuthorizationFilter`. Server bez nje odgovara Blazor stranicom (200, `text/html`), pa
je skill tada dohvaća cijelu povijest kao prije. U odnosu na produkciju (`b129f994`) build nema drugih izmjena u `Server` i
`Shared`.

| Stavka | Vrijednost |
|---|---|
| Verzija | 2026.12.14.0949 |
| Commit | `00df2e24647c7e285498ec532072710f8ab25214` |
| Izlaz | `C:\build\remotely-net10-prod5` |
| `server.zip` SHA-256 | `140a52b2f4d020efd211d12791561069fbcc1427266142f11ecd34ecadc95e8b` |

**Koraci:**
- Paket i skripte poslani skillom (`posalji`) u `C:\ProgramData\Integrator\Prijenos`.
- `Deploy-RemotelyServer.ps1` u `C:\sites\remotely-20261214`: Content 252/252 bez razlike, baza `Remotely`.
- `Switch-RemotelySite.ps1` pokrenut odvojeno (`Start-Process`, ispis u `switch-20261214.log`), jer gasi server preko kojeg
  ide naredba. Oko 10:03 site je na novoj mapi i pool radi. `https://remote.integrator.hr/` je u 10:03:26 vratio 200.

**Provjera:**
- `hostname` na CLOUD traje 6,9 s (prije 43 s), a na BIO RAGUSA SERVER2026 1,7 s.
- IIS log: nova točka vraća 238 B JSON-a, a cijela povijest se više ne dohvaća.
- Od 10:01 u Application logu nema grešaka ni upozorenja. stdout novog procesa je prazan.

**Povratak:** `Switch-RemotelySite.ps1 -SiteName Remotely -PhysicalPath C:\sites\remotely` (stara mapa ostaje).

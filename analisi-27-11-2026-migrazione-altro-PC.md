# Analisi del 27/11/2026: perché, dopo la migrazione sull'altro PC, i canali di MediaMaster hanno perso le uscite

Report finale · analisi svolta il 12–13/12/2026 · MediaMaster 6.1.1 (PC-A) e 6.4.1 (PC-B)

> Copia Markdown di `analisi-27-11-2026-migrazione-altro-PC.html`.

| | |
|---|---|
| **Cosa è successo** | Le assegnazioni canale → uscita del patch sono state cancellate il 27/11 alle 16:58:04. |
| **Causa** | Primo avvio di MediaMaster 6.4.1 su PC-B con le preferenze predefinite, senza le uscite di VideoMapper. |
| **Perché non si è salvato lo spettacolo** | La library usata durante lo show era in sola lettura per l'utente che eseguiva MediaMaster. |
| **Recupero** | Dall'export `MediaMasterShow.mms` delle 20:40: 79 canali su 128 con uscita, ripristinati il 13/12. |

**Legenda del grado**

- **`CERTO`**: dimostrato da date dei file, log, contenuto o hash.
- **`PROBABILE`**: dedotto, coerente con tutti i dati ma senza prova diretta.
- **`NON NOTO`**: non ricostruibile con i dati disponibili.

## 1. Contesto

- **PC-A**: il PC dello spettacolo (DESKTOP-RTOTA1U), utente `admin`, con MediaMaster **6.1.1**. L'8/11 la scheda madre si guasta.
- **PC-B**: l'altro PC, utente `paolo`, con MediaMaster **6.4.1** installato il 27/11, sul quale quel giorno si prepara ed esegue lo spettacolo.
- Il 27/11 il disco di PC-A viene collegato a PC-B. Nella timeline i percorsi di PC-B sono scritti come li vedeva PC-B:
  - `C:` è il disco di PC-B;
  - `D:` è il disco di PC-A. Quindi `D:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` è **la library originale dello spettacolo**, la stessa che su PC-A è `C:\Users\admin\…\Library v6`.
  - Attenzione: `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` su PC-B è un'altra cartella, una copia creata alle 18:26.
- La relazione canale → uscita (layer → output) del Theater mode sta in `Library v6\SimpleModeShow\PatchFile_0.mmtc`: per ogni canale un indice che rimanda alle uscite definite in `VideoMapper\Outputs.xml`. MediaMaster riscrive questo file **a ogni avvio**, sulla library che apre.

### Le library coinvolte

| Cartella (come la vedeva PC-B) | Cosa contiene |
|---|---|
| `D:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` | **ORIGINALE**: la library dello spettacolo di PC-A. Con le uscite fino alle 16:58:04 del 27/11, senza uscite dopo. |
| `C:\Users\paolo\Downloads\ArKaos\…\Library v6` | **COPIA SENZA USCITE**: copiata da D: alle 16:59–17:00. Mai aperta da MediaMaster. |
| `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` | **COPIA SENZA USCITE**: copiata da D: alle 17:37–17:38. |
| `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` | **COPIA SENZA USCITE, IN SOLA LETTURA**: copiata da D: alle 18:26–18:27; gli utenti possono solo leggerla. |

### Fonti usate

- Log di MediaMaster 6.4.1 e VideoMapper del profilo `paolo` (ultimi 10 avvii, dalle 17:38 in poi): la riga “Media Library path” dice quale library è stata aperta.
- Date di creazione e modifica dei file su entrambi i dischi.
- Contenuto e hash SHA-256 dei `PatchFile_0.mmtc` (decodificati campo per campo) e delle copie della library.
- Permessi NTFS delle cartelle sul disco di PC-B.
- L'export dello spettacolo `MediaMasterShow.mms` (27/11 20:40:14).
- Prove su PC-A con MediaMaster 6.1.1 (12–13/12).

**Non disponibili:** i log di Windows e il Prefetch di PC-B (richiedono un amministratore di quel PC); i log di MediaMaster delle sessioni tra le 16:28 e le 17:38, sovrascritti dalla rotazione; il journal NTFS e le shadow copy del disco di PC-A, che non coprono il periodo.

## 2. Timeline

Le righe con **▶ AVVIO MEDIAMASTER** sono gli avvii del programma; **↻ CAMBIO LIBRARY** indica una library scelta a programma aperto. In entrambi i casi è indicata la cartella usata e cosa conteneva in quel momento. Le righe in grassetto nella colonna Ora sono i momenti chiave.

### PC-B · utente paolo · 27/11/2026 salvo dove indicato · MediaMaster 6.4.1

| Ora | Evento | Grado | Fonte |
|---|---|---|---|
| 15:58 | Inizia l'attività di sistema su `C:` (aggiornamenti, profilo di `paolo`).<br>`PROBABILE` È l'accensione di PC-B o l'accesso dell'utente. | `CERTO` | date file |
| prima delle 16:57 | Il disco di PC-A viene collegato e compare come `D:`. Che fosse collegato è certo (alle 16:57 PC-B ci scrive); l'ora esatta no. | `ORA NON NOTA` | log Windows PC-B (non letti) |
| 16:23 | Scaricato `ArKaos_MediaMaster_6_4_1.exe`. | `CERTO` | data file |
| 16:24 | Installato **MediaMaster 6.4.1**: una versione diversa dalla 6.1.1 di PC-A. | `CERTO` | data file |
| 16:26 | Installati SafeNet Sentinel e il driver della chiavetta HASP. | `CERTO` | data file |
| 16:28 | **▶ AVVIO MEDIAMASTER** · **Primo avvio di MediaMaster 6.4.1**: nasce la cartella dei log di `paolo`.<br>`PROBABILE` Con le preferenze predefinite di una nuova installazione: le preferenze di PC-A vengono copiate solo alle 18:22, e tutti gli avvii registrati prima di allora hanno audio predefinito e mapping “restricted”.<br>**Library usata:** `NON NOTA`. Il log è perso. Nelle cartelle predefinite di `paolo` (`C:\Users\paolo\Documents` e `C:\Users\paolo\OneDrive\Documenti`) non risulta nessuna library creata prima delle 17:37: o MediaMaster si è fermato alla finestra di attivazione, o è stata scelta subito `D:\Users\admin\…\Library v6`. | `CERTO` | data file |
| 16:42–16:54 | Scaricato il file di licenza `serial (1).aks`; alle 16:54 MediaMaster scrive `checks.json`.<br>`PROBABILE` Tentativi di attivazione della licenza. | `CERTO` | data file |
| 16:57:56–16:58:00 | **▶ AVVIO MEDIAMASTER** (`PROBABILE`) · In `D:\…\Library v6` vengono riscritti `dmx_patch`, `LibraryState.mlsn`, `TimeCodeLibrary.xml` e la cache: è la sequenza che MediaMaster esegue quando si avvia su una library. Un cambio di library a programma aperto non riscrive il patch (lo si vede alle 18:07 e alle 18:17), quindi si tratta di un avvio, con le preferenze di PC-B già impostate su `D:`.<br>**Library usata:** `D:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` (`CERTO`)<br>**Conteneva:** ORIGINALE CON USCITE. Cue e impostazioni dell'8/11 (`CERTO`); patch con le uscite (`PROBABILE`: non ne resta copia; una sua versione di maggio, cestinata, le aveva, e MediaMaster 6.1.1 le conserva). È l'ultima volta che il patch ha le uscite. | `CERTO` (scritture)<br>`PROBABILE` (avvio) | date file (conservate nelle copie) |
| **16:58:04** | **`D:\…\Library v6\SimpleModeShow\PatchFile_0.mmtc` riscritto SENZA alcuna uscita** (12060 byte). Il contenuto è identico, byte per byte, a quello trovato il 12/12 su PC-A.<br>`PROBABILE` Il motivo: con le preferenze predefinite la 6.4.1 crea un mapping VideoMapper “restricted”, senza uscite; l'indice di uscita di ogni canale non trova corrispondenza e viene azzerato. Il log di questa sessione non esiste più. | `CERTO` (fatto)<br>`PROBABILE` (causa) | data file, hash, contenuto |
| 16:58 | Primo avvio di VideoMapper 6.4.1 (nasce la sua cartella dei log). | `CERTO` | data file |
| 16:59:18 | VideoMapper riscrive `D:\…\Library v6\VideoMapper\Mapping.xml` (78786 byte), aggiungendo un gruppo di uscite vuoto. | `CERTO` | data file, contenuto |
| 16:59:33–17:00:01 | Copia della library da `D:` in `C:\Users\paolo\Downloads\ArKaos` (i media fino alle 18:22). È **successiva allo svuotamento**: il suo `PatchFile_0` è quello vuoto. | `CERTO` | date creazione, hash |
| 17:30 | Installato il driver audio ESI Juli@. | `CERTO` | data file |
| 17:37–17:38 | Seconda copia della library da `D:` in `C:\Users\paolo\OneDrive\Documenti\ArKaos`, anch'essa successiva alle 16:58 e quindi senza uscite. Comprende anche la vecchia library di MediaMaster 4 (`…\MediaMaster\Library`). | `CERTO` | date creazione, contenuto |
| 17:38:25–17:40 | **▶ AVVIO MEDIAMASTER** · Preferenze di PC-B: mapping **“restricted”**, audio predefinito, Art-Net su 2.168.1.100.<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` (`CERTO`)<br>**Conteneva:** COPIA SENZA USCITE | `CERTO` | log MM |
| 17:50:04 | **▶ AVVIO MEDIAMASTER** · Preferenze di PC-B, mapping “restricted”.<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE | `CERTO` | log MM |
| 17:52:52 | **▶ AVVIO MEDIAMASTER** · Preferenze di PC-B, mapping “restricted”.<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE | `CERTO` | log MM |
| 17:58:07 | **▶ AVVIO MEDIAMASTER** · Preferenze di PC-B, mapping “restricted”.<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE | `CERTO` | log MM |
| 18:04:41 | **▶ AVVIO MEDIAMASTER** · Preferenze di PC-B, mapping “restricted”. VideoMapper aperto dalle Preferenze (18:05:33) riscrive `Mapping.xml` in questa library.<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE | `CERTO` | log MM, log VM |
| 18:07:00 | **↻ CAMBIO LIBRARY** · Nella stessa sessione la library viene cambiata a mano, sempre in modalità restricted.<br>**Library usata:** `D:\Users\admin\Documents\ArKaos\MediaMaster\Library v6`<br>**Conteneva:** ORIGINALE SENZA USCITE, già svuotata alle 16:58. | `CERTO` | log MM |
| 18:14:39 | **↻ CAMBIO LIBRARY** · Library cambiata in una cartella sbagliata.<br>**Library usata:** `D:\Users\admin\Documents\ArKaos\MediaMaster`<br>**Conteneva:** NON È UNA LIBRARY: è la cartella che contiene `Library` (MediaMaster 4) e `Library v6`. | `CERTO` | log MM |
| 18:17:31–18:19:25 | **↻ CAMBIO LIBRARY** · `LibraryState.mlsn` riscritto; `PatchFile_0` no, la sua data resta 16:58:04. VideoMapper riavviato riscrive `Mapping.xml` in questa library.<br>**Library usata:** `D:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` · ORIGINALE SENZA USCITE | `CERTO` | log, date file |
| 18:22 | **Copiato `MediaMasterPreferences.prefs` da `D:\Users\admin\AppData\Roaming\ArKaos MediaMaster 6`** nel profilo di `paolo`: sono le preferenze originali di PC-A (audio Juli@, Art-Net, library `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6`, che su PC-B in quel momento non esiste). | `CERTO` | data creazione, contenuto |
| 18:23:08–18:23:22 | **↻ CAMBIO LIBRARY** · Library rimessa su OneDrive (`TextLibrary.xml` di `D:\…\Library v6` riscritto all'uscita); poi MediaMaster viene chiuso.<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE | `CERTO` | log, data file |
| 18:23:29 | **▶ AVVIO MEDIAMASTER** · Ancora preferenze di PC-B (mapping “restricted”), chiuso subito.<br>`PROBABILE` Chiudendosi alle 18:23:22, MediaMaster aveva riscritto le sue preferenze sopra quelle copiate alle 18:22.<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE | `CERTO` | log MM |
| **18:24:21** | **▶ AVVIO MEDIAMASTER** · **Primo avvio con le preferenze di PC-A: mapping VideoMapper completo**, audio Juli@, Art-Net “ALL”.<br>**Library cercata:** `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` → non esiste, il log dice “Media Library root folder cannot be located”<br>**Library usata:** `C:\Users\paolo\OneDrive\Documenti\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE (`CERTO`)<br>`PROBABILE` Sono le preferenze, non la licenza, ad attivare le uscite: il primo avvio con le preferenze originali è anche il primo con mapping completo. | `CERTO` | log MM |
| 18:24:38 | Nella library OneDrive `PatchFile_0.mmtc` viene riscritto (12076 byte): ancora **senza uscite**, perché il contenuto era già vuoto. Il canale 2 ha l'effetto “Ascii Art”, assente nell'export delle 20:40.<br>`PROBABILE` L'effetto era una prova durante la preparazione. | `CERTO` | data file, contenuto |
| 18:26:10–18:27:53 | Creata `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` copiando `D:\Users\admin\Documents\ArKaos\MediaMaster\Library v6`. La cartella eredita permessi che danno agli utenti **solo lettura** (scrittura solo agli Administrators).<br>`PROBABILE` Lo scopo era far funzionare il percorso scritto nelle preferenze di PC-A. | `CERTO` | date creazione, ACL |
| 18:28:26–18:38:22 | **▶ AVVIO MEDIAMASTER** · Preferenze di PC-A, mapping completo. **Nessun file della library viene scritto.**<br>**Library usata:** `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` (`CERTO`)<br>**Conteneva:** COPIA SENZA USCITE, IN SOLA LETTURA: il suo `PatchFile_0` è quello delle 16:58:04.<br>`PROBABILE` Non scrive perché MediaMaster girava come `paolo`, senza privilegi di amministratore. | `CERTO` | log MM, date file |
| 18:38:46–23:41:18 | **▶ AVVIO MEDIAMASTER** · **Sessione dello spettacolo**, preferenze di PC-A, mapping completo.<br>**Library usata:** `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE, IN SOLA LETTURA (`CERTO`) | `CERTO` | log MM |
| 18:38–20:43 | VideoMapper riavviato più volte (18:38, 19:02, 19:23, 19:24, 19:27, 20:41, 20:43).<br>`PROBABILE` In questa fase le uscite dei canali vengono riassegnate a mano: compaiono nell'export delle 20:40 ma in nessun file della library. | `CERTO` | log VM e MM |
| 20:38:56–20:39:49 | Finestra Preferenze aperta più volte; VideoMapper chiuso alle 20:39:40. | `CERTO` | log |
| **20:40:14** | **Export `C:\Users\paolo\OneDrive\Desktop\MediaMasterShow.mms`** (100068 byte, uno ZIP con la cartella `SimpleModeShow`): **79 canali su 128 con un'uscita**. È l'unica copia salvata della mappatura dello spettacolo. | `CERTO` | data file, contenuto |
| 20:41–23:41 | Spettacolo; VideoMapper attivo dalle 20:43:50 alle 23:41:09. | `CERTO` | log VM |
| 23:41:18 | MediaMaster chiuso. In `C:\Users\admin\…\Library v6` non viene scritto nulla: le date restano quelle della copia. Le modifiche fatte durante lo spettacolo sono perse, tranne l'export. | `CERTO` | log, date file |
| 10/12 08:33–08:40 | **▶ AVVIO MEDIAMASTER** · MediaMaster 6.4.1 riaperto, preferenze di PC-A.<br>**Library usata:** `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` · COPIA SENZA USCITE, IN SOLA LETTURA (`CERTO`) | `CERTO` | log MM |

## 3. Conclusioni

1. `CERTO` **Le uscite sono state cancellate il 27/11/2026 alle 16:58:04 nella library originale, `D:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` vista da PC-B.** A quell'ora il file è stato riscritto senza uscite, e ogni copia e ogni avvio successivo ha solo propagato quel contenuto vuoto.
2. `PROBABILE` **La causa è un avvio di MediaMaster 6.4.1 con le preferenze predefinite direttamente sulla library originale.** In quella configurazione il mapping di VideoMapper è “restricted”, senza uscite, e MediaMaster azzera l'uscita di ogni canale quando riscrive il patch all'avvio. Il log di quella sessione non esiste più, ma: tutti gli avvii registrati con preferenze predefinite sono “restricted”; il primo avvio con le preferenze originali (18:24) è “completo”; la 6.1.1 su PC-A conserva le uscite.
3. `MENO PROBABILE` Ipotesi alternativa: la 6.4.1 era partita in una modalità demo senza VideoMapper (“Express”). Non è esclusa del tutto, ma il passaggio a mapping completo coincide con la copia delle preferenze, non con un cambio di licenza.
4. `CERTO` **Durante lo spettacolo nessuna modifica poteva essere salvata:** la library usata, `C:\Users\admin\Documents\ArKaos\MediaMaster\Library v6` di PC-B, era in sola lettura per gli utenti, e nessun suo file risulta scritto dopo la copia. `PROBABILE` che MediaMaster girasse senza privilegi di amministratore (non c'è un log che lo dica, ma è l'unica spiegazione coerente).
5. `CERTO` **L'unica fonte della mappatura dello spettacolo è l'export delle 20:40.** Rispetto al patch vuoto cambia solo il campo uscita: effetti, posizioni e mixing sono identici su tutti i 128 canali. Da lì è stato fatto il ripristino del 13/12.
6. `NON NOTO` Se il patch dell'8/11 coincidesse esattamente con l'export delle 20:40 (le uscite potrebbero essere state assegnate in modo diverso durante lo spettacolo); l'ora esatta del collegamento del disco; quale library abbia aperto l'avvio delle 16:28.

> **In una frase:** MediaMaster riscrive il patch a ogni avvio; avviato su PC-B con le preferenze di fabbrica e direttamente sulla library originale (`D:`), ha cancellato le uscite. Poi la library usata per lo spettacolo non era scrivibile, quindi anche le uscite rifatte a mano non sono state salvate.

## 4. Stato attuale (13/12/2026)

- **PC-A**: `PatchFile_0.mmtc` ripristinato dall'export, verificato con MediaMaster 6.1.1 e nell'interfaccia: 79 canali con uscita (Group Back 32, Group Front 31, Group Front Full 7, Group Sagomati 5, Group Front + Back 4; gli altri 49 su All Outputs).
- **PC-B**: lo stesso file ripristinato in tutte le copie della library sul suo disco; permesso di modifica dato a `paolo`. `NON VERIFICATO` l'avvio della 6.4.1 su PC-B, che si può fare solo lì.
- Restano da sistemare su PC-A, se lo show deve tornare lì: indirizzo Art-Net (2.168.1.100 sulla scheda di rete dello show), le tre uscite video, la chiavetta di licenza.
- Tutti i file originali sono stati copiati prima di ogni modifica, nella cartella di lavoro dell'analisi.

## 5. Come evitarlo la prossima volta

1. **Non avviare MediaMaster sul PC nuovo prima di aver messo a posto preferenze e library**, e mai sulla library originale: lavorare su una copia, tenendo l'originale intatto.
2. Usare la **stessa versione** di MediaMaster su entrambi i PC.
3. Verificare che l'utente che esegue MediaMaster possa **scrivere** nella cartella della library.
4. Fare un **export `.mms`** prima e dopo lo spettacolo, e conservarlo.
5. Usare **ArKaosBackup** (questo repository): il backup comprende library, preferenze, registro e uscite video; sul PC nuovo il programma avvia la versione giusta di MediaMaster direttamente sulla cartella estratta, chiede a quale schermo collegare ogni uscita di VideoMapper e non tocca lo show di quel PC. La guida ([`guide/ArKaosBackup_Guide.md`](guide/ArKaosBackup_Guide.md)) descrive anche la migrazione manuale, passo per passo.

---

Report redatto il 13/12/2026 a partire dall'analisi del 12–13/12. Il dettaglio minuto per minuto, i dati grezzi (elenchi dei file, eventi) e i backup sono nella cartella di lavoro dell'analisi su PC-A.

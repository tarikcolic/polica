# Polica – praćenje serija lijekova u lancu apoteka

Polica prati svaku seriju lijeka od prijema od dobavljača do izdavanja, transfera u drugu apoteku ili otpisa, sa rokom trajanja i nabavnom cijenom. Cilj je da lanac apoteka na vrijeme vidi serije kojima ističe rok, premjesti ih tamo gdje se brže prodaju i smanji gubitak od otpisa.

Seminarski rad iz predmeta Razvoj softvera I (FIT, 2026/27), urađen na početnom projektu predmeta.

| Folder | Sadržaj |
|---|---|
| [`Market.Backend/`](Market.Backend/) | ASP.NET Core Web API, .NET 10, Clean Architecture, CQRS (MediatR), FluentValidation, EF Core (SQL Server), JWT + refresh tokeni |
| [`Market.Frontend/`](Market.Frontend/) | Angular 21 (NgModules, lazy loading), Angular Material, ngx-translate (bosanski/engleski), ng2-charts |
| [`dokumenti/`](dokumenti/) | ER dijagram, dijagram toka serije, istraživanje sličnih aplikacija |
| [`db-backups/`](db-backups/) | backup baze sa demo podacima (`Polica.zip`) |

## Tok serije

![Tok serije](dokumenti/batch-flow.png)

1. **Narudžba dobavljaču**: voditelj apoteke kreira i šalje narudžbu.
2. **Prijem robe po seriji**: farmaceut ili voditelj zaprima robu, svaka serija sa brojem i rokom trajanja; zaliha se računa po ponderisanoj prosječnoj nabavnoj cijeni.
3. **Zaliha**: pregled serija po apoteci, sa nivoom upozorenja i lokacijom na polici; lista lijekova ispod minimalne zalihe.
4. **Izdavanje (FEFO)**: farmaceut izdaje lijek, sistem sam bira serije kojima rok najranije ističe.
5. **Upozorenje o roku**: posao koji se izvršava svaki sat podiže upozorenje kad serija pređe prag (90 i 30 dana, podesivo).
6. **Prijedlog i transfer**: za seriju pred istekom sistem predlaže apoteku koja taj lijek najbrže prodaje; transfer prolazi kroz zahtjev, odobrenje, otpremu i prijem.
7. **Otpis**: ono što se ne proda ni premjesti farmaceut predlaže za otpis, voditelj odobrava; gubitak se vrednuje po nabavnoj cijeni.
8. **Pregled (dashboard)**: administrator vidi cijeli lanac, voditelj svoju apoteku.

Model baze: [`dokumenti/er-diagram.png`](dokumenti/er-diagram.png) (izvor `er-diagram.drawio`).

## Uloge

| Uloga | Šta radi |
|---|---|
| **Administrator lanca** | apoteke, zaposleni (voditelji i farmaceuti), dobavljači, katalog lijekova, šifarnici (proizvođači, farmaceutski oblici, razlozi otpisa), postavke aplikacije (pragovi upozorenja, minimalni rok pri prijemu, period za prijedlog transfera); pregled lanca; čita zalihe, narudžbe, izdavanja, upozorenja, transfere, otpise i izvještaj o gubicima svih apoteka |
| **Voditelj apoteke** | pregled svoje apoteke sa zadacima; narudžbe dobavljaču (kreiranje, slanje, otkazivanje); traži transfere, odobrava ili odbija dolazne, otkazuje odlazne; odobrava ili odbija otpise; izvještaj o gubicima svoje apoteke; sve što radi farmaceut |
| **Farmaceut** | izdavanje lijekova (na recept i bez recepta), prijem robe po seriji, pregled zaliha i lokacija na polici, potvrda upozorenja o roku, otprema i prijem transfera, prijedlog otpisa; čita narudžbe, transfere i otpise svoje apoteke |

Voditelj i farmaceut uvijek vide samo svoju apoteku: apoteka se za svaki zahtjev čita iz baze, ne iz URL-a. Frontend sakriva akcije koje uloga ne smije, a API svaku provjerava ponovo (403).

## Korisnici (demo podaci)

Demo nalozi postoje samo u okruženjima `Development` i `Testing`. Lozinke su demo vrijednosti, nisu tajne.

| Email | Lozinka | Uloga | Apoteka |
|---|---|---|---|
| `admin@polica.local` | `Admin123!` | administrator lanca | – |
| `manager@polica.local` | `Manager123!` | voditelj apoteke | AP-01 Apoteka Centar (Sarajevo) |
| `employee@polica.local` | `Employee123!` | farmaceut | AP-01 |
| `pharmacist.ap01@polica.local` | `Employee123!` | farmaceut | AP-01 |
| `manager.ap02@polica.local` | `Manager123!` | voditelj apoteke | AP-02 Apoteka Stari most (Mostar) |
| `pharmacist1.ap02@polica.local`, `pharmacist2.ap02@polica.local` | `Employee123!` | farmaceut | AP-02 |
| `manager.ap03@polica.local` | `Manager123!` | voditelj apoteke | AP-03 Apoteka Kapija (Tuzla) |
| `pharmacist1.ap03@polica.local`, `pharmacist2.ap03@polica.local` | `Employee123!` | farmaceut | AP-03 |
| `string` | `string` | farmaceut, za Swagger | AP-01 |
| `test` | `test123` | farmaceut, za testove | AP-01 |

Nakon prijave administrator i voditelj vide svoj pregled (dashboard) na `/admin`, farmaceut početnu stranicu. Lozinka mora imati najmanje 8 znakova, bar jedno slovo i jednu cifru.

## Preduslovi

- .NET 10 SDK (10.0.100 ili noviji; verzija je zadana u `Market.Backend/global.json`)
- Visual Studio 2026, Rider 2025.3+ ili VS Code sa C# Dev Kit (Visual Studio 2022 ne može buildati .NET 10)
- Node.js 22 ili 24 LTS (Angular 21 traži `^20.19`, `^22.12` ili `>= 24`)
- SQL Server na `localhost,1433`, korisnik `sa`, lozinka `test` (lokalna demo vrijednost u `Market.Backend/Market.API/appsettings.json`; drugačiju lozinku postavite kroz user-secrets, vidi „Konfiguracija”)
- Repozitorij klonirajte u kratak folder (npr. `C:\rs1`) i jednom uključite duge putanje: `git config --global core.longpaths true`

## Pokretanje

### Backend

Jednom na računaru (HTTPS certifikat za localhost):

```bash
dotnet dev-certs https --trust
```

Iz foldera `Market.Backend`:

```bash
dotnet run --project Market.API --launch-profile https
```

U Visual Studiju: startup projekat `Market.API`, profil `https`.

- API: `https://localhost:7100` (i `http://localhost:5100`, koji preusmjerava na https)
- Swagger: `https://localhost:7100/swagger`
- Baza `Polica` se pri pokretanju sama kreira i migrira, a na praznoj bazi se upisuju demo podaci (vidi „Demo podaci”).

### Frontend

Iz foldera `Market.Frontend`:

```bash
npm ci
npm start
```

Aplikacija: `http://localhost:4200`. Backend mora biti pokrenut.

Ako HTTPS certifikat ne radi, pokrenite backend s profilom `http` i u `src/environments/environment.development.ts` stavite `apiUrl: 'http://localhost:5100'`.

### Testovi

Iz foldera `Market.Backend`:

```bash
dotnet test
```

Unit testovi provjeravaju domensku logiku (statusi narudžbi, transfera i otpisa, FEFO, ponderisana cijena, pragovi upozorenja, mjeseci za grafikon), a integracijski testovi cijeli HTTP tok (uloge, validacija, poslovna pravila) nad in-memory bazom (okruženje `IntegrationTests`).

### Baza iz backupa

`db-backups/Polica.zip` sadrži `Polica.bak`, bazu sa kompletnim demo scenarijem, napravljenu iz svježeg klona repozitorija (migracije + seederi nad praznom bazom). U SSMS-u: Databases → Restore Database → Device → `Polica.bak`, a u polju *Destination → Database* upišite `Polica` (u backupu se baza zove `Polica_Fresh`). Backup je napravljen na SQL Serveru 2025 i vraća se na SQL Server 2025 ili noviji.

Datumi u backupu su datumi dana kada je napravljen (10.12.2026.); za podatke sa današnjim datumima pokrenite API nad praznom bazom (seeder ih sam upisuje).

## Konfiguracija

Sve postavke su u konfiguracijskim fajlovima, ništa nije hardkodirano u kodu.

| | Development | Testing | Production |
|---|---|---|---|
| Namjena | svakodnevni razvoj | lokalno, ponaša se kao produkcija | server |
| Backend profil | `https` / `http` | `https-testing` | – |
| Frontend | `npm start` | `npm run start:testing` | `npm run build` |
| Baza | `Polica` | `Polica_Testing` | iz konfiguracije servera |
| Demo podaci | da | da | ne |
| Swagger | da | ne | ne |
| Detalji greške (stack trace) u odgovoru | da | ne | ne |
| JWT ključ | `DEV_ONLY_…` | `TESTING_ONLY_…` | tajni ključ u `Jwt__Key` |
| Email | ispis u log (`[DEV EMAIL]`) | ispis u log | SMTP (`Email__Smtp__Host`…) |

**Backend**: `appsettings.json` važi za sva okruženja, a `appsettings.Development.json` / `appsettings.Testing.json` ga dopunjavaju. Ključevi `DEV_ONLY_…` i `TESTING_ONLY_…` su javni (u repozitoriju su) i dozvoljeni su samo u svom okruženju; produkcija bez pravog ključa (najmanje 32 znaka) se ne pokreće.

**Tajne** (stvarne lozinke i ključevi) nikad ne idu u repozitorij. U razvoju se čuvaju u .NET user-secrets (projekat `Market.API`, okruženje Development), u produkciji u varijablama okruženja servera:

| Vrijednost | Kada | user-secrets (Development) | varijabla okruženja (Production) |
|---|---|---|---|
| Connection string | ako vaš lokalni `sa` nema lozinku `test` | `ConnectionStrings:Main` | `ConnectionStrings__Main` |
| JWT ključ | produkcija | – | `Jwt__Key` |
| SMTP server i nalog | za stvarno slanje emaila (link za zaboravljenu lozinku) | `Email:Smtp:Host`, `Email:Smtp:UserName`, `Email:Smtp:Password` | `Email__Smtp__Host`, `Email__Smtp__UserName`, `Email__Smtp__Password` |
| Adresa frontenda (link u emailu) | produkcija | – | `Frontend__BaseUrl` |
| Dozvoljene domene (CORS) | produkcija | – | `Cors__AllowedOrigins__0` |

Primjer (iz foldera `Market.Backend`):

```bash
dotnet user-secrets set "ConnectionStrings:Main" "Server=localhost,1433;Database=Polica;User ID=sa;Password=VASA_LOZINKA;TrustServerCertificate=True;MultipleActiveResultSets=true" --project Market.API
dotnet user-secrets list --project Market.API
```

**Frontend**: konfiguracija je javna (završava u browseru), pa sadrži samo adresu API-ja, nikad tajne. Uvijek se importuje `environments/environment`:

| Fajl | Kada se koristi |
|---|---|
| `src/environments/environment.development.ts` | `npm start` / `ng serve` (API `https://localhost:7100`) |
| `src/environments/environment.testing.ts` | `npm run start:testing` (API `https://localhost:7100`) |
| `src/environments/environment.ts` | `npm run build` (produkcija; `apiUrl` postavite prije objave) |

Pragovi upozorenja o roku, minimalni rok trajanja pri prijemu (180 dana) i period za prijedlog transfera (30 dana) nisu u fajlovima, nego u bazi: administrator ih mijenja na ekranu **Postavke** (`/admin/settings`).

## Konvencije

- **Količine** su uvijek u **pakovanjima** (kutija sa `PackSize` tableta), nikad u tabletama ili mililitrima.
- **Serija** je jedan lot jednog lijeka (broj serije i rok trajanja); ista serija u više apoteka je jedan red `Batch` i po jedan red `StockItem` za svaku apoteku.
- **Rok trajanja**: serija čiji rok ističe **danas ili ranije** smatra se isteklom (ne izdaje se i ne premješta, može se otpisati).
- **FEFO** (first expired, first out): izdavanje uzima samo serije koje nisu istekle ni povučene, prvo onu kojoj rok najranije ističe (pri istom roku odlučuje broj serije); ako upotrebljive zalihe nema dovoljno za neku stavku, cijelo izdavanje se odbija (nema djelimičnog izdavanja).
- **Cijene** su u KM. Prosječna nabavna cijena zalihe je ponderisani prosjek, zaokružen na 4 decimale; izdavanje, transfer i otpis pamte cijenu u trenutku kada roba napušta policu.
- **Kretanja zalihe**: svaka promjena količine (prijem, izdavanje, transfer, otpis) upisuje red u `StockMovements` u istoj transakciji, pa zbir kretanja uvijek odgovara količini.
- **Vrijeme**: u bazi se čuva u UTC-u; „danas”, mjeseci u izvještajima i prikaz u aplikaciji računaju se po vremenu u Sarajevu. Datumi i brojevi su u formatu `bs-BA` (npr. `09.12.2026.`, `1.234,50 KM`).

## Arhitektura ukratko

- **Backend** (Clean Architecture): `Market.Domain` (entiteti sa poslovnim pravilima u metodama, npr. `StockTransferEntity.Ship`), `Market.Application` (CQRS: komanda ili upit + validator + handler po funkcionalnosti, MediatR), `Market.Infrastructure` (EF Core, Fluent API konfiguracije, migracije, seederi, posao upozorenja), `Market.API` (tanki kontroleri, autorizacijske politike). Konkurentne izmjene iste zalihe štiti `RowVersion` (409 umjesto prepisivanja).
- **Frontend**: lazy-loaded Angular moduli po funkcionalnosti (`src/app/modules/admin/...`), API servisi u `src/app/api-services`, zajedničke komponente (status badge, prazno stanje, paginator, modal za potvrdu) u `modules/shared`.

## Demo podaci

Na praznoj bazi API pri prvom pokretanju (okruženja `Development` i `Testing`) upisuje kompletan demo scenarij, sa datumima računatim od današnjeg dana, pa podaci nikad ne zastare:

- 3 apoteke, 2 dobavljača, šifarnici, oko 30 lijekova (neki s minimalnom zalihom, pa lista „Niska zaliha” ima redove);
- zalihe nastale prijemom narudžbi u posljednjih 12 mjeseci, sa serijama koje su već istekle, ističu za 20 dana, za 60 dana i za oko godinu dana;
- izdavanja svaki dan u posljednjih 60 dana, s jasno različitom potrošnjom po apoteci (AP-02 prodaje analgetike oko tri puta brže od AP-01, pa prijedlog transfera ima smisla);
- narudžbe i transferi u svakom statusu, odobreni otpisi u posljednjih sedam mjeseci (grafikon gubitaka), te otpisi na čekanju i odbijeni.

Svaka promjena zalihe nastaje kroz iste domenske operacije kao u aplikaciji (prijem, izdavanje, otprema, prijem transfera, otpis), pa zbir kretanja zalihe (`StockMovements`) za svaku stavku odgovara njenoj količini. Upozorenja o roku podiže posao upozorenja pri pokretanju API-ja.

Scenarij se upisuje samo u bazu bez zaliha, narudžbi i izdavanja; ponovno pokretanje API-ja ne dodaje ništa. Za svjež demo obrišite bazu i pokrenite API ponovo (iz foldera `Market.Backend`):

```bash
dotnet ef database drop --project Market.Infrastructure --startup-project Market.API
```

Kod: `Market.Infrastructure/Database/Seeders` (`StaticDataSeeder`: obavezni šifarnici u migraciji; `DynamicDataSeeder`: osnovni demo nalozi i matični podaci; `DemoDataSeeder`: scenarij).

## Migracije

Iz foldera `Market.Backend` (prvi put `dotnet tool restore` instalira odgovarajuću verziju `dotnet-ef` iz `dotnet-tools.json`):

```bash
dotnet tool restore
dotnet ef migrations add NazivMigracije -p Market.Infrastructure -s Market.API -o Migrations
```

Package Manager Console (Default project: `Market.Infrastructure`, startup projekat `Market.API`):

```powershell
Add-Migration NazivMigracije
```

Baza se ažurira sama pri pokretanju API-ja (ili `Update-Database`).

## Linkovi

- Repozitorij: <https://github.com/tarikcolic/polica>
- GitHub Project (Kanban tabla sa issueima): <https://github.com/users/tarikcolic/projects/2>
- Dokumenti: [`dokumenti/er-diagram.png`](dokumenti/er-diagram.png), [`dokumenti/batch-flow.png`](dokumenti/batch-flow.png), [`dokumenti/research/`](dokumenti/research/) (slične aplikacije)
- Početni projekat predmeta: <https://github.com/adil-fit-ba/rs1-2026-27>

# API Services

## Šta su API servisi?

`api-services` sadrže **tanke servise** koji komuniciraju direktno sa backend API kontrolerima.

To su servisi:
* **1:1 sa backend kontrolerima** – jedan servis po kontroleru
* **bez poslovne logike** – samo HTTP pozivi
* **bez UI logike** – ne brinu se o forme, validacijama, notifikacijama
* **bez lokalnog state-a** – ne čuvaju podatke
* **bez transformacija** – vraćaju podatke onakve kakve backend vrati
* **samo poziv → DTO ulaz / DTO izlaz**

Ovo je **najniži FE sloj** koji priča s backendom.

---

## Arhitektura - Gdje ide šta?

```
Backend (C# Controllers)
         ↓
    API Servisi (1:1 mapping)
         ↓
    Komponente (direktno koriste API servise)
         ↓
    (opciono) Form Servisi (za reusable forme)
```

**Princip:** Komponente direktno koriste API servise. Ako ista forma postoji u više komponenti (npr. add + edit), izvlačimo je u **Form servis**.

---

## Struktura foldera

```
api-services/
├── auth/
│   ├── auth-api.model.ts
│   └── auth-api.service.ts
├── dosage-forms/
│   ├── dosage-forms-api.model.ts
│   └── dosage-forms-api.service.ts
├── manufacturers/
│   ├── manufacturers-api.model.ts
│   └── manufacturers-api.service.ts
├── write-off-reasons/
│   ├── write-off-reasons-api.model.ts
│   └── write-off-reasons-api.service.ts
└── readme.md
```

Polica (#4): starter servisi za prodavnicu (`catalog`, `currencies`, `orders`, `product-categories`,
`products`, `promotions`) su obrisani zajedno s njihovim backend kontrolerima. Primjeri ispod i dalje
koriste kategorije proizvoda (`ProductCategories`) jer opisuju obrazac; kod je dostupan u git historiji
(commit "Import starter project"). Novi servisi (npr. `pharmacies/`, `suppliers/`) prate isti obrazac.

Svaki folder predstavlja jedan backend kontroler:

| Folder | Kontroler | Šta radi |
|--------|-----------|----------|
| `auth/` | `/api/auth` | prijava (`login`), obnova tokena (`refresh`), odjava (`logout`), zaboravljena i nova lozinka (`forgot-password`, `reset-password`), profil (`me`) i promjena lozinke (`change-password`) |
| `dosage-forms/` | `/api/dosage-forms` | Polica (#6) šifarnik farmaceutskih oblika: lista, `lookup` (sve stavke za dropdown), CRUD |
| `manufacturers/` | `/api/manufacturers` | Polica (#6) šifarnik proizvođača: lista, `lookup`, CRUD |
| `write-off-reasons/` | `/api/write-off-reasons` | Polica (#6) šifarnik razloga otpisa: lista, `lookup` (sa `requiresNote`), CRUD |
| `cities/` | `/api/cities` | Polica (#7) gradovi (samo čitanje): `lookup` za dropdown |
| `pharmacies/` | `/api/pharmacies` | Polica (#7) registar apoteka: lista, `lookup` (samo aktivne), `getById`, `create`, `update`, `activate`, `deactivate` |
| `employees/` | `/api/employees` | Polica (#8) zaposleni (korisnici iz startera + apoteka): lista, `getById`, `create`, `update`, `activate`, `deactivate` |
| `suppliers/` | `/api/suppliers` | Polica (#9) registar dobavljača: lista, `lookup` (samo aktivni), `checkTaxNumberAvailable` (async validator JIB-a), `getById`, `create`, `update`, `activate`, `deactivate` |
| `medications/` | `/api/medications` | Polica (#10) katalog lijekova: lista (pretraga, filteri, sortiranje), `search` (autocomplete, samo aktivni), `getById`, `create`, `update`, `activate`, `deactivate` |
| `settings/` | `/api/settings` | Polica (#11) postavke aplikacije: `get` (sve uloge), `update` (administrator) |
| `purchase-orders/` | `/api/purchase-orders` | Polica (#12) narudžbe dobavljačima: lista (filteri: status, dobavljač, apoteka, datum kreiranja), `getById` (sa stavkama), `create`, `update` (samo nacrt), `send`, `cancel` (voditelj apoteke) |

---

## Konvencije imenovanja

### Folderi
```
kebab-case, jednina ili množina prema backend kontroleru
Primjer: product-categories, products, auth
```

### Fajlovi
```
{entity}-api.model.ts    // DTOs i interfejsi
{entity}-api.service.ts  // HTTP servis
```

### Klase i interfejsi
```typescript
// REQUEST modeli (input za backend)
ListProductCategoriesRequest
CreateProductCommand
UpdateProductCommand
CreateProductCategoryCommand
UpdateProductCategoryCommand

// RESPONSE modeli (output sa backenda)
ListProductCategoriesResponse
ListProductCategoriesQueryDto
GetProductCategoryByIdQueryDto
CreatedResponse   // zajednički odgovor na create (core/models/created-response.ts)

// SERVISI
ProductCategoriesApiService
ProductsApiService
AuthApiService
```

---

## Anatomija API servisa

### 1. Model fajl (`*-api.model.ts`)

Sadrži **samo TypeScript tipove** – DTOs koji se koriste za komunikaciju s backendom.

```typescript
import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

// REQUEST - šta šaljemo backendu
export class ListProductCategoriesRequest extends BasePagedQuery {
  search?: string | null;
  onlyEnabled?: boolean | null;
}

// RESPONSE ITEM - jedan objekat iz liste
export interface ListProductCategoriesQueryDto {
  id: number;
  name: string;
  isEnabled: boolean;
}

// RESPONSE - šta dobijamo nazad
export type ListProductCategoriesResponse = PageResult<ListProductCategoriesQueryDto>;

// COMMAND - za CREATE / UPDATE
export interface CreateProductCategoryCommand {
  name: string;
  isEnabled: boolean;
}

export interface UpdateProductCategoryCommand {
  name: string;
  isEnabled: boolean;
}
```

Odgovor na `create` nema svoj model: svi API servisi koriste zajednički `CreatedResponse` iz `core/models/created-response.ts` (vidi "Povratne vrijednosti" ispod).

**Pravila:**
- Koristimo tipove koji odgovaraju backend DTOs
- `Request` sufiks za query parametre
- `Response` sufiks za odgovore
- `Command` sufiks za create/update payloade
- Nullable property definišemo kao `property?: type | null`

---

### 2. Service fajl (`*-api.service.ts`)

Sadrži **samo HTTP pozive** prema backend kontroleru.

```typescript
import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ListProductCategoriesRequest,
  ListProductCategoriesResponse,
  GetProductCategoryByIdQueryDto,
  CreateProductCategoryCommand,
  UpdateProductCategoryCommand
} from './product-categories-api.model';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';

@Injectable({
  providedIn: 'root',
})
export class ProductCategoriesApiService {
  private readonly baseUrl = `${environment.apiUrl}/ProductCategories`;
  private http = inject(HttpClient);

  /**
   * Lista kategorija sa query parametrima.
   */
  list(request?: ListProductCategoriesRequest): Observable<ListProductCategoriesResponse> {
    const params = request ? buildHttpParams(request as any) : undefined;
    return this.http.get<ListProductCategoriesResponse>(this.baseUrl, { params });
  }

  /**
   * Dohvat jedne kategorije po ID-u.
   */
  getById(id: number): Observable<GetProductCategoryByIdQueryDto> {
    return this.http.get<GetProductCategoryByIdQueryDto>(`${this.baseUrl}/${id}`);
  }

  /**
   * Kreiranje nove kategorije → 201 { id }.
   */
  create(payload: CreateProductCategoryCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }

  /**
   * Izmjena postojeće kategorije → 204.
   */
  update(id: number, payload: UpdateProductCategoryCommand): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, payload);
  }

  /**
   * Brisanje kategorije → 204.
   */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
```

**Pravila:**
- `providedIn: 'root'` – singleton servis
- `inject()` umjesto `constructor()` dependency injection
- `baseUrl` property za endpoint
- Metode vraćaju `Observable<T>`
- `create()` vraća `Observable<CreatedResponse>`, a akcije bez rezultata (`update`, `delete`, ...) `Observable<void>` (vidi "Povratne vrijednosti")
- Bez `.subscribe()` – to radi komponenta/state servis
- Bez `try/catch` – error handling je na višem nivou
- Bez transformacija podataka

---

## CRUD konvencije

| Operacija | HTTP metod | Backend endpoint | Metoda servisa | Odgovor |
|-----------|-----------|------------------|----------------|---------|
| **Lista** | GET | `/ProductCategories` | `list(request?)` | 200, `PageResult<...>` |
| **Dohvat po ID** | GET | `/ProductCategories/{id}` | `getById(id)` | 200, DTO |
| **Kreiranje** | POST | `/ProductCategories` | `create(payload)` | 201, `CreatedResponse` (`{ id }`) |
| **Izmjena** | PUT | `/ProductCategories/{id}` | `update(id, payload)` | 204, `void` |
| **Brisanje** | DELETE | `/ProductCategories/{id}` | `delete(id)` | 204, `void` |

---

## Povratne vrijednosti

Pravilo vrijedi za sve API servise:

* **Svaki `create()`** (u `currencies/` to je `createRate()`) vraća `Observable<CreatedResponse>`, tj. `Observable<{ id: number }>`.
  Backend odgovara sa `201 Created` i tijelom `{ "id": 5 }`, a komponenta po potrebi koristi `id` (npr. za prelazak na dodavanje slike).
  Tip je zajednički i nalazi se u `core/models/created-response.ts` – ne pravi se novi tip po servisu i **ne koristi se `Observable<number>`**.
* **Akcije bez rezultata** (`update`, `delete`, `enable`, `disable`, `changeStatus`, `deleteImage`, `logout`, ...) backend završava sa `204 No Content`, bez tijela. Servis vraća `Observable<void>`.
* Sve ostalo (`list`, `getById`, `convert`, ...) vraća odgovarajući DTO sa `200 OK`.

---

## ✅ Dobri primjeri

```typescript
// ✅ Čist API poziv
list(request?: ListProductsRequest): Observable<ListProductsResponse> {
  const params = request ? buildHttpParams(request) : undefined;
  return this.http.get<ListProductsResponse>(this.baseUrl, { params });
}

// ✅ Jednostavan endpoint
getById(id: number): Observable<GetProductByIdQueryDto> {
  return this.http.get<GetProductByIdQueryDto>(`${this.baseUrl}/${id}`);
}

// ✅ Explicit tipizacija
create(payload: CreateProductCommand): Observable<CreatedResponse> {
  return this.http.post<CreatedResponse>(this.baseUrl, payload);
}
```

---

## ❌ Loši primjeri

```typescript
// ❌ NE - poslovna logika u API servisu
list(request?: ListProductsRequest): Observable<Product[]> {
  return this.http.get<Product[]>(this.baseUrl).pipe(
    map(products => products.filter(p => p.isActive)), // ❌ filtriranje
    tap(products => console.log('Loaded products'))    // ❌ logging
  );
}

// ❌ NE - UI logika u API servisu
create(payload: CreateProductCommand): Observable<CreatedResponse> {
  return this.http.post<CreatedResponse>(this.baseUrl, payload).pipe(
    tap(() => this.toastr.success('Product created!')) // ❌ notifikacija
  );
}

// ❌ NE - lokalni state
private products: Product[] = []; // ❌ čuvanje podataka

list(): Observable<Product[]> {
  if (this.products.length > 0) { // ❌ caching
    return of(this.products);
  }
  return this.http.get<Product[]>(this.baseUrl);
}

// ❌ NE - transformacija podataka
getById(id: number): Observable<ProductViewModel> {
  return this.http.get<ProductDto>(`${this.baseUrl}/${id}`).pipe(
    map(dto => this.mapToViewModel(dto)) // ❌ mapping
  );
}
```

---

## Gdje ide šta?

| Odgovornost | Gdje? |
|-------------|-------|
| HTTP poziv prema backendu | ✅ API servis |
| Tipizacija (DTOs) | ✅ API model |
| Poslovna logika | ❌ Komponenta |
| UI logika | ❌ Komponenta |
| Validacija formi | ❌ Reactive Forms (komponenta) |
| Error handling | ❌ Komponenta / Interceptor |
| Loading state | ❌ Komponenta (BaseComponent) |
| Transformacija podataka | ❌ Komponenta (ako je jednostavna) |
| Caching | ❌ Komponenta (ako treba) |
| Notifikacije | ❌ Komponenta |
| **Kreiranje formi** | ✅ **Form servis (ako se reusuje)** |

---

---

## Kako koristiti API servise?

API servise koristimo **DIREKTNO u komponentama**.

```typescript
// ✅ DOBRO - direktno u komponenti
export class ProductListComponent extends BaseListPagedComponent<
  ListProductsQueryDto,
  ListProductsRequest
> {
  private api = inject(ProductsApiService);
  
  ngOnInit() {
    this.initList();
  }
  
  protected override loadPagedData(): void {
    this.startLoading();
    
    this.api.list(this.request).subscribe({
      next: (result) => {
        this.handlePageResult(result);
        this.stopLoading();
      },
      error: (err) => this.stopLoading(err.message)
    });
  }
}
```

**Zato što:**
- ✅ Kod je jednostavan i jasan
- ✅ Sve na jednom mjestu - lakše za učenje
- ✅ Nema nepotrebnih apstrakcija
- ✅ Prirodan flow podataka

---

## Query parametri

Koristimo helper funkciju `buildHttpParams` za query string parametire:

```typescript
list(request?: ListProductsRequest): Observable<ListProductsResponse> {
  const params = request ? buildHttpParams(request) : undefined;
  return this.http.get<ListProductsResponse>(this.baseUrl, { params });
}
```

Ova funkcija automatski:
- Pretvara objekt u `HttpParams`
- Preskače `null` i `undefined` vrijednosti
- Enkoduje specijalne karaktere

---

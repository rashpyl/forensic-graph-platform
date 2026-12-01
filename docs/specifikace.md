# Specifikace bakalářské práce

## Název práce

Návrh a implementace grafové analytické aplikace pro vizualizaci, predikci a ukládání kriminalistických událostí

---

## 1. Úvod a motivace

Kriminalistická analýza pracuje s rozsáhlými a silně propojenými daty – událostmi, osobami, lokalitami, důkazy a jejich vzájemnými vztahy. Pro analytika často nejsou podstatné jednotlivé záznamy, ale vazby mezi nimi: tatáž osoba ve více případech, několik událostí na stejném místě nebo nepřímé spojení dvou osob přes společné známé.

Grafový přístup umožňuje takové vazby přirozeně reprezentovat a dotazovat se na ně. Tato práce se zaměřuje na návrh a implementaci prototypu systému, který nad kriminalistickými daty používá grafový datový model. Model je uložen v relační databázi PostgreSQL a grafové dotazy (okolí uzlu, cesty mezi entitami) jsou realizovány rekurzivními dotazy SQL. Při očekávaném rozsahu dat toto řešení umožňuje provádět potřebné vztahové a analytické dotazy při nižší architektonické složitosti. Součástí práce je zdůvodnění této volby oproti specializované grafové databázi.

---

## 2. Cíl práce

Hlavní cíle práce:

- Navrhnout grafový datový model kriminalistických událostí
- Navrhnout grafový datový model kriminalistických událostí
- Implementovat webovou aplikaci pro správu a vizualizaci těchto dat, určenou pro více uživatelů s rozdílnými oprávněními
- Realizovat analytický modul nad grafovou strukturou umožňující výpočet grafových metrik (např. degree centrality), vyhledávání cest mezi entitami, analýzu propojenosti a agregované statistické dotazy nad kriminalistickými daty
- Implementovat a experimentálně vyhodnotit metody predikce vazeb (link prediction)
- Zajistit ochranu citlivých dat a dohledatelnost změn
- Formou rozhovorů a dotazníkového šetření s potenciálními uživateli (policisty/analytiky) ověřit užitečnost aplikace jako celku i jednotlivých funkcí a zapracovat jejich připомínky do návrhu systému
- Diskutovat etické aspekty prediktivní kriminalistiky

Výstupem bude funkční prototyp systému a experimentální vyhodnocení navržených metod.

---

## 3. Funkční požadavky

### 3.1 Správa dat

Systém umožňuje:

- Evidenci kriminalistických událostí s atributy: název, popis, adresa, čas spáchání, závažnost (na škále 1–5) a GPS souřadnice
- Vytváření, editaci a mazání těchto událostí
- Evidenci osob s atributy: jméno a příjmení, seznam telefonních čísel, fyzický popis, seznam občanství a seznam čísel dokladů (pas apod.)
- Vytváření, editaci a mazání osob a jejich vyhledávání podle jména (autocomplete)
- Přiřazení osoby ke konkrétní události s určením její role (oběť, podezřelý, svědek, pachatel, oznamovatel, policista) a odebrání tohoto přiřazení
- Vzájemné propojení událostí (např. souvislost, návaznost) s volitelnou textovou poznámkou k danému vztahu a jeho zrušení
- Stránkovaný výpis událostí s možností filtrování podle časového rozmezí a rozmezí závažnosti
- Stránkovaný výpis osob s fulltextovým vyhledáváním

---

### 3.2 Mapová vizualizace

Systém umožňuje:

- Zobrazení všech georeferencovaných událostí na interaktivní mapě
- Barevné odlišení markerů podle závažnosti události a jejich shlukování (clustering) při oddálení mapy pro přehlednost ve vysoce zatížených oblastech
- Zobrazení náhledové bubliny (tooltip) s názvem, adresou a závažností při najetí na marker
- Založení nové události na konkrétní poloze kliknutím přímo do mapy
- Otevření detailního postranního panelu události po kliknutí na marker
- Legendu barevného odlišení závažnosti
- Filtrování zobrazených událostí podle časového rozmezí a typu/závažnosti
- Agregované zobrazení hustoty událostí v dané oblasti (heatmap)
- Zobrazení statistik za vybraný region (např. počet a průměrná závažnost událostí)

---

### 3.3 Vztahová (grafová) vizualizace

Po výběru konkrétní události nebo osoby systém umožňuje:

- Zobrazit seznam osob přiřazených k dané události včetně jejich role
- Zobrazit seznam událostí propojených s danou událostí včetně poznámky ke vztahu a tato propojení spravovat (přidávat/odebírat)
- Zobrazit vztahy vybrané entity a jejích přímo souvisejících entit (osob, událostí, lokalit) formou interaktivního grafu (uzly a hrany)
- Interaktivně rozšiřovat zobrazený graf o další úroveň vztahů (např. rozkliknutím sousedního uzlu)
- Zobrazit predikované vazby (viz kapitola 6) vizuálně odlišeně od vazeb zaznamenaných, včetně jejich skóre a zdůvodnění

---

### 3.4 Statistický modul

Systém poskytuje souhrnné analytické přehledy nad evidovanými daty, zejména:

- Počet a rozložení událostí podle typu a závažnosti
- Vývoj počtu událostí v čase (trendy, sezónnost)
- Identifikaci lokalit s nejvyšším výskytem událostí (hotspoty)
- Identifikaci nejvíce propojených osob a událostí v síti (degree centrality)
- Velikost a počet souvislých komponent grafu (izolované případy vs. rozsáhlé propojené sítě)
- Celkové souhrnné počty evidovaných entit (osoby, události, vztahy)

Konkrétní rozsah a prioritizace jednotlivých přehledů bude upřesněna na základě konzultace s odborníkem z praxe (policejním analytikem).

---

### 3.5 Prediktivní vrstva

Nad vybudovaným grafovým modelem systém umožňuje:

- Zobrazit odhadovanou pravděpodobnost dosud neevidovaného vztahu mezi dvěma entitami (link prediction)
- Navrhnout možné souvislosti mezi událostmi (volitelně, viz kapitola 6)
- Prezentovat tyto predikce jako doplňkovou informaci v rámci grafové vizualizace a detailu entity, nikoli jako automatické rozhodnutí (viz etické aspekty, kapitola 9)

---

### 3.6 Uživatelé a oprávnění

Systém musí umožňovat:

- Přihlášení uživatelů
- Přidělení rolí s rozdílnými oprávněními (administrátor, analytik, čtenář)
- Správu uživatelských účtů administrátorem
- Souběžnou práci více uživatelů bez nechtěného přepsání cizích změn

---

## 4. Datový model

Grafový datový model bude uložen v relační databázi PostgreSQL. Uzly i vztahy budou reprezentovány tabulkami, grafové dotazy rekurzivními dotazy SQL.

### 4.1 Typy uzlů

- CrimeEvent – nese i atributy polohy (adresa, GPS souřadnice)

- Person

### 4.2 Typy vztahů

- PERSON_INVOLVED_IN_EVENT
- EVENT_RELATED_TO_EVENT
- PERSON_ASSOCIATED_WITH_PERSON

Každý uzel a vztah bude mít definované atributy (časová značka, role, typ, váha vztahu apod.).

Součástí práce bude zdůvodnění zvoleného grafového modelu a porovnání uložení grafu v relační databázi se specializovanou grafovou databází.

---

## 5. Architektura systému

Systém bude navržen jako webová aplikace:

- **Backend** – REST API
- **Datová vrstva** – databáze PostgreSQL
- **Frontend** – webové rozhraní (mapa + graf)
- **ML modul** – samostatná část pro trénování a vyhodnocení modelů

Architektura bude dokumentována pomocí diagramů.

---

## 6. ML komponenta

V práci bude implementována úloha **predikce vazeb v grafu (link prediction)**: odhad pravděpodobnosti, že mezi dvěma uzly existuje vazba, která dosud není v datech zaznamenána. Výsledky slouží analytikovi jako podnět k prověření, nikoli jako zjištěný fakt.

Primární úlohou je predikce skrytých vazeb mezi osobami. Volitelně bude stejný přístup použit pro vyhledávání souvisejících událostí (např. události hlášené odděleně, ale pravděpodobně způsobené stejnými aktéry).

### Implementované metody:

- Common Neighbors
- Adamic-Adar
- Node2Vec + klasifikátor (např. logistická regrese)

### Vyhodnocení:

- ROC-AUC
- Precision
- Recall

---

## 7. Experimentální vyhodnocení

### 7.1 Vyhodnocení prediktivního modelu

Experimentální část bude zahrnovat:

- Popis datasetu (veřejně dostupná síť kriminálních vazeb a syntetická data se strukturou odpovídající reálným sítím)
- Rozdělení dat na trénovací a testovací část
- Srovnání metod
- Interpretaci výsledků

### 7.2 Uživatelský výzkum

Za účelem ověření praktické užitečnosti aplikace proběhne kvalitativní i kvantitativní šetření mezi potenciálními uživateli (policisty, kriminalistickými analytiky):

- Polostrukturované rozhovory s jedním nebo více policejními experty zaměřené na reálné potřeby při vyšetřování a na zpětnou vazbu k navrženým funkcím (zejména statistický modul a predikční vrstva, viz kapitoly 3.4 a 3.5)
- Dotazníkové šetření hodnotící vnímanou užitečnost a prioritu jednotlivých funkcí aplikace (např. formou škálových otázek)
- Shrnutí získaných zjištění a jejich promítnutí do finální podoby funkčních požadavků a prioritizace implementovaných funkcí
- Diskuse omezení tohoto šetření (velikost a reprezentativnost vzorku respondentů)

---

## 8. Nefunkční požadavky

- Modulární architektura
- Přehledné uživatelské rozhraní
- Reprodukovatelnost experimentů
- Dokumentovaný zdrojový kód
- Automatizované testy
- Bezpečnost citlivých dat a odolnost vůči útokům (viz kapitola 9)

---

## 9. Bezpečnost

Systém musí zajistit bezpečnost citlivých dat a odolnost vůči běžným útokům, zejména:

- Autentizaci uživatelů a autorizaci každého požadavku podle role
- Ochranu přihlášení proti hádání hesel
- Ochranu komunikace mezi webovým rozhraním a serverem (HTTPS, ochrana proti CSRF a XSS)
- Validaci vstupních dat při vytváření a změně záznamů
- Omezení zobrazení citlivých osobních údajů podle role
- Záznam všech změn dat (kdo, kdy, co změnil) v auditním logu, který nelze zpětně upravit

---

## 10. Etické aspekty

Práce bude obsahovat diskusi:

- Rizika zesilování datových biasů
- Limity prediktivní kriminalistiky
- Odpovědné použití analytických nástrojů

---

## 11. Očekávaný výstup

- Funkční prototyp aplikace
- Implementovaný a vyhodnocený model predikce vazeb
- Zdokumentovaná architektura systému
- Kompletní text bakalářské práce
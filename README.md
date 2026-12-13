# 🌋 Progetto Geyser — Modulo Server (Back-End REST API)

> **Laboratorio di Web Services — Applicazione Distribuita**
> **Data:** 11/12/2026 · **Modulo:** Back-End REST API (C#)
> **Team Server:** Pietro Rosso, Marco Vitale, Luca Varale

![C#](https://img.shields.io/badge/C%23-ASP.NET%20Core-512BD4?logo=dotnet&logoColor=white)
![API](https://img.shields.io/badge/API-REST-009688)
![Formato](https://img.shields.io/badge/Formato-JSON-informational)
![Endpoint](https://img.shields.io/badge/Endpoint-11-success)

---

## 📑 Indice

- [Panoramica e Architettura](#-panoramica-e-architettura)
- [Stack Tecnologico](#️-stack-tecnologico)
- [Contratto API](#-contratto-api-endpoint-esposti)
- [Stato dello Sviluppo](#-stato-dello-sviluppo)
- [Team e Contributi](#-team-e-contributi)

---

## 📌 Panoramica e Architettura

Il modulo Server costituisce il nodo centrale (*Single Source of Truth*) del sistema distribuito **Geyser**, una piattaforma per la gestione di un menù digitale, degli ordini e delle consegne tramite fattorini.

Espone un'interfaccia **RESTful su HTTP** che consente ai tre client dell'ecosistema (**Mobile**, **Web Browser** e **Desktop**) di interrogare e aggiornare i dati in modo sincronizzato.

---

## 🛠️ Stack Tecnologico

| Ambito | Dettaglio |
|---|---|
| **Linguaggio & Framework** | C# con ASP.NET Core (Minimal API / Web API) per prestazioni elevate e gestione asincrona |
| **Formato Dati** | JSON (`System.Text.Json`) con convenzione `camelCase` concordata con i team client |
| **Sicurezza & Rete** | Policy CORS abilitate (`builder.Services.AddCors`) per consentire le richieste dal Client Browser |
| **Testing & Strumenti** | Swagger UI (collaudo endpoint), Visual Studio / VS Code, Git/GitHub (con `.gitignore` per .NET per escludere `bin/` e `obj/`), AI-Assisted Coding (Claude & Gemini) |

---

## 🔌 Contratto API (Endpoint Esposti)

Il server espone **11 endpoint REST** suddivisi tra diagnostica, gestione del menù e logistica fattorini.

### Diagnostica & Menù

| Metodo | Endpoint | Parametri | Descrizione Funzionale |
|---|---|---|---|
| `GET` | `/api/health` | Nessuno | Verifica lo stato di connessione e raggiungibilità del server |
| `GET` | `/api/menu` | Nessuno | Restituisce l'elenco completo delle pietanze nel menù |
| `GET` | `/api/menu/{id}` | `id` (Route) | Restituisce i dettagli di un singolo piatto tramite ID |
| `POST` | `/api/menu` | Body JSON | Inserisce una nuova pietanza all'interno del menù |
| `PUT` | `/api/menu/{id}` | `id`, Body JSON | Modifica i dati di un piatto esistente |
| `DELETE` | `/api/menu/{id}` | `id` (Route) | Elimina definitivamente un piatto dal menù |

### Logistica & Fattorini

| Metodo | Endpoint | Parametri | Descrizione Funzionale |
|---|---|---|---|
| `GET` | `/api/fattorini/citta` | Nessuno | Restituisce la lista delle città attive dotate di warehouse |
| `GET` | `/api/fattorini/ordini/{citta}` | `citta` (Route) | Restituisce gli ordini disponibili per una specifica città |
| `POST` | `/api/fattorini/ordini` | Body JSON | Registra un nuovo ordine effettuato da un cliente |
| `PUT` | `/api/fattorini/ordini/{id}` | `id`, Body JSON | Aggiorna lo stato di un ordine (es. in preparazione, consegnato) |
| `DELETE` | `/api/fattorini/ordini/{id}` | `id` (Route) | Rimuove un ordine già consegnato o cancellato |

---

## 🚀 Stato dello Sviluppo

### ✅ Funzionalità Implementate (Fase 1)

- **Endpoint:** tutti gli 11 endpoint HTTP sono operativi e testati tramite Swagger UI.
- **Seeding iniziale:** all'avvio il server carica un catalogo predefinito di **10 pietanze** complete (nome, prezzo, ingredienti, descrizione e immagine).
- **Logistica geografica:** gestione delle consegne basata su una lista bilanciata di città internazionali con warehouse attive.
- **Integrazione:** piena compatibilità cross-origin (CORS) e contratti JSON allineati con i gruppi Mobile, Web e Desktop.

### ⚠️ Limiti Attuali e Sviluppi Futuri

- **Persistenza in-memory:** i dati risiedono attualmente in memoria centrale; al riavvio del server lo stato viene ripristinato ai 10 piatti iniziali (prevista futura integrazione con database relazionale/NoSQL).
- **Sicurezza:** assenza di autenticazione/autorizzazione basata su ruoli (es. JWT) per distinguere clienti e fattorini.
- **Geolocalizzazione:** le città delle warehouse sono statiche e prive di calcolo dinamico delle distanze.

---

## 👥 Team e Contributi

Tutti i membri hanno partecipato attivamente alla fase di ideazione, progettazione dell'architettura e coordinamento con gli altri gruppi.

| Membro | Contributi |
|---|---|
| **Luca Varale** | Creazione e strutturazione del catalogo menù, definizione coerente della lista delle città/warehouse, redazione della relazione tecnica finale e della documentazione Markdown per GitHub |
| **Marco Vitale** | Definizione dei modelli dati C# (`Piatto`, `Ordine`), implementazione degli endpoint CRUD (`/api/menu`), popolamento del catalogo iniziale, configurazione della repository GitHub (`.gitignore` per .NET) e supporto all'integrazione inter-gruppo |
| **Pietro Rosso** | Definizione dei modelli dati C#, sviluppo core del server e degli endpoint CRUD, generazione tramite AI e integrazione degli asset visivi (immagini dei piatti) nel catalogo |

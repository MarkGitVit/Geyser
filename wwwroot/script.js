// Se la pagina è servita dal backend, usa lo stesso host (IP, dominio, localhost...).
// Se la apri come file locale (file://), ripiega su localhost.
const BASE_URL = location.protocol === "file:"
  ? "http://localhost:5000"
  : location.origin;

const API_URL = `${BASE_URL}/api/menu`;
const API_CITTA_URL = `${BASE_URL}/api/fattorini/citta`;
const API_ORDINI_URL = `${BASE_URL}/api/fattorini/ordini`;

const menuPiatti = [];
let carrello = [];

const IMMAGINE_SEGNAPOSTO =
  "data:image/svg+xml;utf8," +
  encodeURIComponent(
    '<svg xmlns="http://www.w3.org/2000/svg" width="300" height="200">' +
    '<rect width="100%" height="100%" fill="#ddd"/>' +
    '<text x="50%" y="50%" font-family="sans-serif" font-size="18" fill="#777" ' +
    'text-anchor="middle" dominant-baseline="middle">Immagine non disponibile</text>' +
    "</svg>"
  );

function normalizzaPiatto(p) {
  return {
    id: p.id,
    nome: p.nomePiatto ?? p.nome,
    descrizione: p.descrizione,
    prezzo: String(p.prezzo).replace(",", "."),
    immagine: p.immagineBase64 ?? p.immagine
  };
}





//FUNZIONE GET



function costruisciDataUrl(base64) {
  let testo = String(base64).trim();

  // Già un data URL: rimuovo solo spazi/a capo dalla parte base64
  if (testo.startsWith("data:image")) {
    const [intestazione, dati = ""] = testo.split(",");
    return intestazione + "," + dati.replace(/\s/g, "");
  }

  testo = testo.replace(/\s/g, "").replace(/-/g, "+").replace(/_/g, "/");

  let mime = "image/jpeg";
  if (testo.startsWith("iVBOR")) mime = "image/png";
  else if (testo.startsWith("R0lGOD")) mime = "image/gif";
  else if (testo.startsWith("UklGR")) mime = "image/webp";
  else if (testo.startsWith("PHN2Zy") || testo.startsWith("PD94bW")) mime = "image/svg+xml";

  return `data:${mime};base64,${testo}`;
}

function base64ToPng(base64) {
  return new Promise(resolve => {
    if (!base64 || String(base64).trim().length < 20) {
      resolve(IMMAGINE_SEGNAPOSTO);
      return;
    }

    const immagine = new Image();

    immagine.onload = () => {
      try {
        const canvas = document.createElement("canvas");
        canvas.width = immagine.width || 300;
        canvas.height = immagine.height || 200;
        canvas.getContext("2d").drawImage(immagine, 0, 0);
        resolve(canvas.toDataURL("image/png"));
      } catch (e) {
        console.warn("Conversione in PNG fallita, uso l'immagine originale:", e);
        resolve(immagine.src);
      }
    };

    immagine.onerror = () => {
      console.warn("Immagine base64 non valida, uso il segnaposto");
      resolve(IMMAGINE_SEGNAPOSTO);
    };

    // onload/onerror impostati PRIMA di src
    immagine.src = costruisciDataUrl(base64);
  });
}

async function GetPiatto(id) {
  try {
    const response = await fetch(`${API_URL}/${id}`);
    if (!response.ok) throw new Error("Errore HTTP: " + response.status);

    const piatto = normalizzaPiatto(await response.json());
    piatto.immagine = await base64ToPng(piatto.immagine);
    return piatto;
  } catch (error) {
    console.error("Errore nella richiesta del piatto:", error);
    return null;
  }
}

async function GetMenu() {
  try {
    const response = await fetch(API_URL);
    if (!response.ok) throw new Error("Errore HTTP: " + response.status);

    const dati = await response.json();
    const piatti = dati.map(normalizzaPiatto);

    // Converto tutte le immagini in parallelo; un'immagine rotta non blocca il menu
    await Promise.all(
      piatti.map(async piatto => {
        piatto.immagine = await base64ToPng(piatto.immagine);
      })
    );
    return piatti;
  } catch (error) {
    console.error("Errore nella richiesta del menu:", error);
    return [];
  }
}

const bottone = document.getElementById("btn-carica");
const stato = document.getElementById("stato");

bottone.addEventListener("click", async () => {
  stato.innerText = "Caricamento...";
  bottone.disabled = true;

  caricaCitta();
  const dati = await GetMenu();

  if (!dati.length) {
    stato.innerText = "Nessun piatto ricevuto (controlla la console).";
  } else {
    menuPiatti.length = 0;
    menuPiatti.push(...dati);
    mostraMenu();
    stato.innerText = "Menu caricato!";
  }

  bottone.disabled = false;
});


//FINE GET


function mostraMenu() {
  const menuContainer = document.getElementById("menu-container");
  menuContainer.innerHTML = "";

  menuPiatti.forEach(piatto => {
    const itemDiv = document.createElement("div");
    itemDiv.classList.add("menu-item");
    itemDiv.innerHTML = `
      <div>
        <h3>${piatto.nome}</h3>
        <p>${piatto.descrizione}</p>
        <div class="price">€ ${Number(piatto.prezzo).toFixed(2)}</div>
        <img src="${piatto.immagine}" alt="${piatto.nome}" class="piatto-img">
      </div>
      <div class="azioni-piatto">
        <input type="number" class="qta-input" id="qta-${piatto.id}" min="1" max="99" value="1" aria-label="Quantità di ${piatto.nome}">
        <button onclick="aggiungiAlCarrello(${piatto.id})">Aggiungi</button>
      </div>
    `;
    menuContainer.appendChild(itemDiv);
  });
}

const QUANTITA_MAX = 99;

function leggiQuantita(valore) {
  const n = parseInt(valore, 10);
  return Number.isNaN(n) ? null : Math.min(n, QUANTITA_MAX);
}

function aggiungiAlCarrello(idPiatto) {
  const piattoTrovato = menuPiatti.find(p => p.id === idPiatto);
  if (!piattoTrovato) return;

  const campo = document.getElementById(`qta-${idPiatto}`);
  const quantita = leggiQuantita(campo ? campo.value : 1);

  if (quantita === null || quantita < 1) {
    alert("Inserisci una quantità di almeno 1.");
    if (campo) campo.value = 1;
    return;
  }

  const elementoEsistente = carrello.find(item => item.id === idPiatto);

  if (elementoEsistente) {
    elementoEsistente.quantita = Math.min(elementoEsistente.quantita + quantita, QUANTITA_MAX);
  } else {
    carrello.push({ ...piattoTrovato, quantita });
  }

  if (campo) campo.value = 1;
  aggiornaCarrello();
}

// Cambia la quantità scrivendo un numero nel carrello (0 = rimuovi)
function impostaQuantita(idPiatto, valore) {
  const quantita = leggiQuantita(valore);
  const elemento = carrello.find(item => item.id === idPiatto);
  if (!elemento) return;

  if (quantita === null) {          // campo vuoto o non valido: ripristino
    aggiornaCarrello();
    return;
  }
  if (quantita < 1) {
    rimuoviDalCarrello(idPiatto);
    return;
  }
  elemento.quantita = quantita;
  aggiornaCarrello();
}

function rimuoviDalCarrello(idPiatto) {
  carrello = carrello.filter(item => item.id !== idPiatto);
  aggiornaCarrello();
}

function aggiornaCarrello() {
  const cartItemsContainer = document.getElementById("cart-items");
  const cartTotalPrice = document.getElementById("cart-total-price");

  if (carrello.length === 0) {
    cartItemsContainer.innerHTML = `<p class="empty-cart">Il carrello è vuoto</p>`;
    cartTotalPrice.innerText = "0.00";
    return;
  }

  cartItemsContainer.innerHTML = "";
  let totale = 0;

  carrello.forEach(item => {
    const subtotal = Number(item.prezzo) * item.quantita;
    totale += subtotal;

    const cartItemDiv = document.createElement("div");
    cartItemDiv.classList.add("cart-item");
    cartItemDiv.innerHTML = `
      <span class="cart-nome">${item.nome}</span>
      <input type="number" class="qta-input" min="0" max="${QUANTITA_MAX}" value="${item.quantita}"
             aria-label="Quantità di ${item.nome}" onchange="impostaQuantita(${item.id}, this.value)">
      <span class="cart-subtotale">€ ${subtotal.toFixed(2)}</span>
      <button class="btn-rimuovi" onclick="rimuoviDalCarrello(${item.id})"
              aria-label="Rimuovi ${item.nome} dal carrello" title="Rimuovi">✕</button>
    `;
    cartItemsContainer.appendChild(cartItemDiv);
  });

  cartTotalPrice.innerText = totale.toFixed(2);
}

//FUNZIONE GET CITTA

// Accetta sia un elenco di stringhe sia un elenco di oggetti
function nomeCitta(voce) {
  if (typeof voce === "string") return voce.trim();
  return String(voce.citta ?? voce.città ?? voce.nome ?? voce.name ?? "").trim();
}

// Lancia un errore se qualcosa va storto, così caricaCitta() può mostrarne il motivo
async function GetCitta() {
  const response = await fetch(API_CITTA_URL);
  if (!response.ok) throw new Error("HTTP " + response.status);

  const dati = await response.json();
  const elenco = Array.isArray(dati) ? dati : Object.values(dati);

  // Tolgo vuoti e duplicati, poi ordino alfabeticamente
  return [...new Set(elenco.map(nomeCitta).filter(Boolean))]
    .sort((a, b) => a.localeCompare(b, "it"));
}

async function caricaCitta() {
  const select = document.getElementById("citta");
  const scelta = select.value;
  select.innerHTML = '<option value="">Caricamento città...</option>';

  let citta;
  try {
    citta = await GetCitta();
  } catch (e) {
    console.error("Errore nella richiesta delle città:", e);
    select.innerHTML = "";
    const opzione = document.createElement("option");
    opzione.value = "";
    opzione.textContent = "Errore: " + e.message;
    select.appendChild(opzione);
    return;
  }

  if (!citta.length) {
    select.innerHTML = '<option value="">Nessuna città nel server</option>';
    return;
  }

  select.innerHTML = '<option value="">Seleziona una città</option>';
  citta.forEach(nome => {
    const opzione = document.createElement("option");
    opzione.value = nome;
    opzione.textContent = nome;
    select.appendChild(opzione);
  });

  if (citta.includes(scelta)) select.value = scelta;
}

caricaCitta();

//FINE GET CITTA


async function inviaOrdine() {
  if (carrello.length === 0) {
    alert("Il carrello è vuoto! Aggiungi prima qualche piatto.");
    return;
  }

  const intestatario = document.getElementById("intestatario").value.trim();
  const citta = document.getElementById("citta").value.trim();
  const indirizzo = document.getElementById("indirizzo").value.trim();
  const richiesteParticolari = document.getElementById("richieste").value.trim();

  if (!intestatario || !citta || !indirizzo) {
    alert("Compila intestatario, indirizzo e seleziona una città.");
    return;
  }

  // Stesso formato del request body dell'API
  const ordine = {
    citta,
    indirizzo,
    piatti: carrello.map(item => ({
      idPiatto: Number(item.id),
      quantita: item.quantita
    })),
    richiesteParticolari,
    intestatario
  };

  const pulsante = document.getElementById("checkout-btn");
  pulsante.disabled = true;

  try {
    const response = await fetch(API_ORDINI_URL, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(ordine)
    });

    if (!response.ok) {
      // Il corpo della risposta spiega quale campo il server ha rifiutato
      const dettaglio = await response.text();
      console.error("Risposta del server:", dettaglio);
      throw new Error("Errore HTTP: " + response.status);
    }

    alert("Ordine effettuato con successo! Grazie per aver scelto il nostro ristorante.");
    carrello = [];
    aggiornaCarrello();
    document.getElementById("intestatario").value = "";
    document.getElementById("citta").value = "";
    document.getElementById("indirizzo").value = "";
    document.getElementById("richieste").value = "";
  } catch (error) {
    console.error("Errore nell'invio dell'ordine:", error);
    alert("Impossibile inviare l'ordine. Controlla la console per i dettagli.");
  } finally {
    pulsante.disabled = false;
  }
}

//EASTER EGG

const EASTER_EGG_IMG = "easter.jpg";

function mostraEasterEgg() {
  if (document.getElementById("easter-egg")) return;

  const overlay = document.createElement("div");
  overlay.id = "easter-egg";
  overlay.innerHTML = `
    <div class="easter-box">
      <img src="${EASTER_EGG_IMG}" alt="Easter egg">
      <p>Enrico pasquale pratticò</p>
      <small>con due T e l'accento sulla O</small>
    </div>`;
  overlay.addEventListener("click", () => overlay.remove());
  document.body.appendChild(overlay);
}

// Trigger 1: 5 click sul titolo entro 3 secondi
let clickTitolo = 0;
let timerTitolo;
document.querySelector("header h1").addEventListener("click", () => {
  clickTitolo++;
  clearTimeout(timerTitolo);
  timerTitolo = setTimeout(() => (clickTitolo = 0), 3000);
  if (clickTitolo >= 5) {
    clickTitolo = 0;
    mostraEasterEgg();
  }
});

// Trigger 2: Konami code (↑ ↑ ↓ ↓ ← → ← → B A)
const KONAMI = ["ArrowUp","ArrowUp","ArrowDown","ArrowDown","ArrowLeft","ArrowRight","ArrowLeft","ArrowRight","b","a"];
let posKonami = 0;
document.addEventListener("keydown", e => {
  const tasto = e.key.length === 1 ? e.key.toLowerCase() : e.key;
  posKonami = tasto === KONAMI[posKonami] ? posKonami + 1 : (tasto === KONAMI[0] ? 1 : 0);
  if (posKonami === KONAMI.length) {
    posKonami = 0;
    mostraEasterEgg();
  }
});

//FINE EASTER EGG
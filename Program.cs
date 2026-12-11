using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// ============================================================
//  PORTA: l'hosting (es. Render) la passa con la variabile PORT.
//  In locale resta 5000. Ascolta su tutte le interfacce, così
//  da un altro dispositivo puoi aprire http://<IP-del-PC>:5000
// ============================================================
var port = Environment.GetEnvironmentVariable("PORT") ?? "5000";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

// ============================================================
//  CREDENZIALI E PASSWORD
//  Se esistono le variabili d'ambiente (o le chiavi in appsettings)
//  SwaggerUser, SwaggerPassword, AdminPassword, ForceDeletePassword
//  vengono usate quelle. Altrimenti valgono i valori qui sotto.
//  Online conviene impostarle come variabili d'ambiente e
//  togliere le password dal codice.
// ============================================================
var swaggerUser = builder.Configuration["SwaggerUser"] ?? "admin";
var swaggerPassword = builder.Configuration["SwaggerPassword"] ?? "admin";

// Password per le operazioni di amministrazione (PUT/DELETE menu, ordini, stato)
var adminPassword = builder.Configuration["AdminPassword"] ?? "Formagginomio67";

// Password speciale: permette di cancellare un ordine anche se non è ancora stato preso in carico
var forceDeletePassword = builder.Configuration["ForceDeletePassword"] ?? "geysergasato4";
// ============================================================

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddOpenApi(); // necessario per app.MapOpenApi(), altrimenti /openapi/v1.json dà errore 500

builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

var app = builder.Build();

// Logger con categoria dedicata (usabile anche dentro le funzioni locali)
var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("MenuApi");

// Protegge /swagger e /openapi con autenticazione Basic (finestra di login del browser).
// Deve stare PRIMA di MapOpenApi / UseSwagger / UseSwaggerUI.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    if (path.StartsWithSegments("/swagger") || path.StartsWithSegments("/openapi"))
    {
        if (!IsSwaggerAuthorized(context, swaggerUser, swaggerPassword))
        {
            logger.LogWarning("Accesso a {Path} negato: credenziali mancanti o errate", path);
            context.Response.Headers.WWWAuthenticate = "Basic realm=\"Swagger\"";
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
    }

    await next();
});

app.MapOpenApi();
app.UseSwagger();
app.UseSwaggerUI();

// NOTA: UseHttpsRedirection() è stato tolto. Online l'HTTPS lo gestisce l'hosting
// (proxy) e il redirect dentro l'app può creare loop o errori.

app.UseCors();
app.UseDefaultFiles();   // se apri "/" serve index.html
app.UseStaticFiles();    // serve tutto il contenuto di wwwroot

var menuFilePath = Path.Combine(app.Environment.ContentRootPath, "menu.json");
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    WriteIndented = true
};

logger.LogInformation("Avvio applicazione. File menu: {MenuFilePath}", menuFilePath);

var menu = await LoadMenuAsync(menuFilePath, jsonOptions, logger);
var menuLock = new SemaphoreSlim(1, 1);

// Warehouse (città attive per i fattorini): sola lettura, quindi non serve alcun lock
var warehousesFilePath = Path.Combine(app.Environment.ContentRootPath, "warehouses.json");
var warehouses = await LoadWarehousesAsync(warehousesFilePath, jsonOptions, logger);

// Ordini: letti e scritti, quindi serve un lock
var ordersFilePath = Path.Combine(app.Environment.ContentRootPath, "ordini.json");
var orders = await LoadOrdersAsync(ordersFilePath, jsonOptions, logger);
var ordersLock = new SemaphoreSlim(1, 1);

// ---------- Menu ----------

app.MapGet("/api/menu", async () =>
{
    await menuLock.WaitAsync();
    try
    {
        logger.LogInformation("GET /api/menu: restituiti {Count} piatti", menu.Count);
        return menu.ToArray();
    }
    finally
    {
        menuLock.Release();
    }
})
.WithName("GetMenu")
.WithSummary("Restituisce il menu")
.WithDescription("Restituisce tutti i piatti salvati nel file JSON.")
.Produces<MenuItem[]>(StatusCodes.Status200OK);

app.MapGet("/api/health", () =>
{
    return "Hello Word";
})
.WithName("CheckConnessione")
.WithSummary("Controllo connessione")
.WithDescription("Restituisce Hello Word se la connessione è attiva")
.Produces(StatusCodes.Status200OK);

app.MapGet("/api/menu/{id:int}", async (int id) =>
{
    await menuLock.WaitAsync();
    try
    {
        var item = menu.FirstOrDefault(menuItem => menuItem.Id == id);
        if (item is null)
        {
            logger.LogWarning("GET /api/menu/{Id}: piatto non trovato", id);
            return Results.NotFound();
        }

        logger.LogInformation("GET /api/menu/{Id}: trovato '{NomePiatto}'", id, item.NomePiatto);
        return Results.Ok(item);
    }
    finally
    {
        menuLock.Release();
    }
})
.WithName("GetMenuItemById")
.WithSummary("Restituisce un piatto per ID")
.WithDescription("Restituisce il piatto con l'ID specificato, oppure 404 se non esiste.")
.Produces<MenuItem>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status404NotFound);

app.MapPost("/api/menu", async (MenuItemRequest request) =>
{
    await menuLock.WaitAsync();
    try
    {
        var nextId = menu.Count == 0 ? 1 : checked(menu.Max(item => item.Id) + 1);
        var item = new MenuItem(nextId, request.NomePiatto, request.Prezzo, request.Descrizione, request.ImmagineBase64);
        menu.Add(item);
        try
        {
            await SaveMenuAsync(menuFilePath, menu, jsonOptions, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "POST /api/menu: salvataggio fallito per '{NomePiatto}', rollback eseguito", request.NomePiatto);
            menu.RemoveAt(menu.Count - 1);
            throw;
        }

        logger.LogInformation("POST /api/menu: creato piatto {Id} '{NomePiatto}' (prezzo: {Prezzo})",
            item.Id, item.NomePiatto, item.Prezzo);
        return TypedResults.Created($"/api/menu/{item.Id}", item);
    }
    finally
    {
        menuLock.Release();
    }
})
.WithName("AddMenuItem")
.WithSummary("Aggiunge un piatto al menu")
.WithDescription("Aggiunge un piatto con un ID assegnato automaticamente e lo salva in menu.json.")
.Produces<MenuItem>(StatusCodes.Status201Created);

app.MapPut("/api/menu/{id:int}", async (
    int id,
    MenuItemRequest request,
    [FromHeader(Name = "X-Admin-Password")] string? password) =>
{
    if (password != adminPassword)
    {
        logger.LogWarning("PUT /api/menu/{Id}: tentativo non autorizzato o password mancante", id);
        return Results.Unauthorized();
    }

    await menuLock.WaitAsync();
    try
    {
        var index = menu.FindIndex(menuItem => menuItem.Id == id);
        if (index < 0)
        {
            logger.LogWarning("PUT /api/menu/{Id}: piatto non trovato", id);
            return Results.NotFound();
        }

        var previous = menu[index];
        var updated = new MenuItem(id, request.NomePiatto, request.Prezzo, request.Descrizione, request.ImmagineBase64);
        menu[index] = updated;

        try
        {
            await SaveMenuAsync(menuFilePath, menu, jsonOptions, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PUT /api/menu/{Id}: salvataggio fallito, rollback eseguito", id);
            menu[index] = previous;
            throw;
        }

        logger.LogInformation("PUT /api/menu/{Id}: piatto aggiornato da '{OldName}' a '{NewName}'",
            id, previous.NomePiatto, updated.NomePiatto);
        return Results.Ok(updated);
    }
    finally
    {
        menuLock.Release();
    }
})
.WithName("UpdateMenuItem")
.WithSummary("Aggiorna un piatto")
.WithDescription("Sostituisce i dati del piatto con l'ID specificato (richiede header X-Admin-Password), oppure restituisce 404 se non esiste.")
.Produces<MenuItem>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status401Unauthorized)
.Produces(StatusCodes.Status404NotFound);

app.MapDelete("/api/menu/{id:int}", async (
    int id,
    [FromHeader(Name = "X-Admin-Password")] string? password) =>
{
    if (password != adminPassword)
    {
        logger.LogWarning("DELETE /api/menu/{Id}: tentativo non autorizzato o password mancante", id);
        return Results.Unauthorized();
    }

    await menuLock.WaitAsync();
    try
    {
        var index = menu.FindIndex(menuItem => menuItem.Id == id);
        if (index < 0)
        {
            logger.LogWarning("DELETE /api/menu/{Id}: piatto non trovato", id);
            return Results.NotFound();
        }

        var removed = menu[index];
        menu.RemoveAt(index);

        try
        {
            await SaveMenuAsync(menuFilePath, menu, jsonOptions, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "DELETE /api/menu/{Id}: salvataggio fallito, rollback eseguito", id);
            menu.Insert(index, removed);
            throw;
        }

        logger.LogInformation("DELETE /api/menu/{Id}: eliminato piatto '{NomePiatto}'", id, removed.NomePiatto);
        return Results.NoContent();
    }
    finally
    {
        menuLock.Release();
    }
})
.WithName("DeleteMenuItem")
.WithSummary("Elimina un piatto")
.WithDescription("Elimina il piatto con l'ID specificato (richiede header X-Admin-Password), oppure restituisce 404 se non esiste.")
.Produces(StatusCodes.Status204NoContent)
.Produces(StatusCodes.Status401Unauthorized)
.Produces(StatusCodes.Status404NotFound);

// ---------- Fattorini ----------

app.MapGet("/api/fattorini/citta", () =>
{
    logger.LogInformation("GET /api/fattorini/citta: restituiti {Count} warehouse", warehouses.Count);
    return warehouses;
})
.WithName("GetCittaAttive")
.WithSummary("Restituisce le città attive")
.WithDescription("Restituisce tutte le città in cui l'azienda è attiva, con ID e coordinate del warehouse di ciascuna.")
.Produces<List<Warehouse>>(StatusCodes.Status200OK);

// Il fattorino riceve l'ordine disponibile (Stato == true) con ID minore nella città scelta.
// L'ordine passa a Stato = false (in consegna), così nessun altro fattorino lo riceve.
app.MapGet("/api/fattorini/ordini/{citta}", async (string citta) =>
{
    var warehouse = warehouses.FirstOrDefault(w =>
        string.Equals(w.Citta, citta, StringComparison.OrdinalIgnoreCase));

    if (warehouse is null)
    {
        logger.LogWarning("GET /api/fattorini/ordini/{Citta}: città non attiva", citta);
        return Results.NotFound(new { messaggio = $"Nessun warehouse attivo nella città '{citta}'." });
    }

    await ordersLock.WaitAsync();
    try
    {
        var ordine = orders
            .Where(o => o.Stato &&
                        string.Equals(o.Citta, warehouse.Citta, StringComparison.OrdinalIgnoreCase))
            .OrderBy(o => o.Id)
            .FirstOrDefault();

        if (ordine is null)
        {
            logger.LogInformation("GET /api/fattorini/ordini/{Citta}: nessun ordine disponibile", warehouse.Citta);
            return Results.NotFound(new { messaggio = $"Nessun ordine disponibile a {warehouse.Citta}." });
        }

        // Il fattorino lo prende: Stato -> false (in consegna)
        var index = orders.FindIndex(o => o.Id == ordine.Id);
        var assegnato = ordine with { Stato = false };
        orders[index] = assegnato;

        try
        {
            await SaveOrdersAsync(ordersFilePath, orders, jsonOptions, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "GET /api/fattorini/ordini/{Citta}: salvataggio fallito, rollback eseguito", warehouse.Citta);
            orders[index] = ordine;
            throw;
        }

        logger.LogInformation("GET /api/fattorini/ordini/{Citta}: ordine {Id} assegnato (in consegna)",
            warehouse.Citta, assegnato.Id);
        return Results.Ok(assegnato);
    }
    finally
    {
        ordersLock.Release();
    }
})
.WithName("GetOrdiniPerCitta")
.WithSummary("Assegna l'ordine disponibile più vecchio di una città")
.WithDescription("Restituisce l'ordine disponibile con ID minore nella città indicata e lo segna in consegna (stato=false). Se non ce ne sono, restituisce 404 con un messaggio.")
.Produces<Order>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status404NotFound);

// ---------- Ordini ----------

app.MapPost("/api/fattorini/ordini", async (OrderRequest request) =>
{
    // 1) Controllo città: prima di tutto
    if (string.IsNullOrWhiteSpace(request.Citta))
        return Results.BadRequest(new { messaggio = "La città di consegna è obbligatoria." });

    var warehouse = warehouses.FirstOrDefault(w =>
        string.Equals(w.Citta, request.Citta.Trim(), StringComparison.OrdinalIgnoreCase));
    if (warehouse is null)
        return Results.BadRequest(new { messaggio = $"Nessun warehouse attivo nella città '{request.Citta}'." });

    // 2) Controllo degli altri campi
    if (string.IsNullOrWhiteSpace(request.Intestatario))
        return Results.BadRequest(new { messaggio = "L'intestatario è obbligatorio." });
    if (string.IsNullOrWhiteSpace(request.Indirizzo))
        return Results.BadRequest(new { messaggio = "L'indirizzo di consegna è obbligatorio." });
    if (request.Piatti is null || request.Piatti.Count == 0)
        return Results.BadRequest(new { messaggio = "L'ordine deve contenere almeno un piatto." });
    if (request.Piatti.Any(p => p.Quantita <= 0))
        return Results.BadRequest(new { messaggio = "Ogni piatto deve avere quantità maggiore di 0." });

    // 3) Dall'ID ricavo nome e prezzo dal menu (lock del menu, rilasciato subito)
    var piatti = new List<OrderItem>();
    await menuLock.WaitAsync();
    try
    {
        // Se lo stesso piatto compare più volte, sommo le quantità
        foreach (var gruppo in request.Piatti.GroupBy(p => p.IdPiatto))
        {
            var piatto = menu.FirstOrDefault(m => m.Id == gruppo.Key);
            if (piatto is null)
                return Results.BadRequest(new { messaggio = $"Il piatto con ID {gruppo.Key} non esiste nel menu." });

            if (!TryParsePrice(piatto.Prezzo, out var prezzoUnitario))
            {
                logger.LogError("POST /api/ordini: prezzo non valido ('{Prezzo}') per il piatto {Id} '{NomePiatto}'",
                    piatto.Prezzo, piatto.Id, piatto.NomePiatto);
                return Results.Problem(
                    detail: $"Il piatto '{piatto.NomePiatto}' ha un prezzo non valido nel menu.",
                    statusCode: StatusCodes.Status500InternalServerError);
            }

            piatti.Add(new OrderItem(piatto.Id, piatto.NomePiatto, gruppo.Sum(p => p.Quantita), prezzoUnitario));
        }
    }
    finally
    {
        menuLock.Release();
    }

    // 4) Totale: somma (prezzo unitario x quantità), con decimal per evitare errori di arrotondamento
    var totale = Math.Round(piatti.Sum(p => p.PrezzoUnitario * p.Quantita), 2);

    // 5) Salvo l'ordine (lock degli ordini)
    await ordersLock.WaitAsync();
    try
    {
        var nextId = orders.Count == 0 ? 1 : checked(orders.Max(o => o.Id) + 1);
        var order = new Order(
            nextId,
            warehouse.Citta,
            request.Indirizzo.Trim(),
            piatti,
            new Coordinate(warehouse.Latitudine, warehouse.Longitudine), // coordinate warehouse dal server
            totale,
            request.RichiesteParticolari,
            request.Intestatario.Trim(),
            true); // Stato = true: ordine appena creato, disponibile

        orders.Add(order);
        try
        {
            await SaveOrdersAsync(ordersFilePath, orders, jsonOptions, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "POST /api/ordini: salvataggio fallito, rollback eseguito");
            orders.RemoveAt(orders.Count - 1);
            throw;
        }

        logger.LogInformation("POST /api/ordini: creato ordine {Id} per '{Intestatario}' a {Citta}, {Indirizzo} (totale: {Totale})",
            order.Id, order.Intestatario, order.Citta, order.Indirizzo, order.Totale);
        return Results.Created($"/api/fattorini/ordini/{order.Citta}", order);
    }
    finally
    {
        ordersLock.Release();
    }
})
.WithName("AddOrder")
.WithSummary("Aggiunge un ordine")
.WithDescription("Controlla la città, ricava nome e prezzo dei piatti dal menu a partire dall'ID e calcola il totale. Le coordinate del warehouse vengono ricavate dalla città. L'ordine nasce con stato=true.")
.Produces<Order>(StatusCodes.Status201Created)
.Produces(StatusCodes.Status400BadRequest);

// Il fattorino ha consegnato: l'ordine viene eliminato.
// Con forceDeletePassword si può eliminare anche un ordine non ancora preso in carico.
app.MapDelete("/api/fattorini/ordini/{id:int}", async (
    int id,
    [FromHeader(Name = "X-Admin-Password")] string? password) =>
{
    var isAdmin = password == adminPassword;
    var isForceDelete = password == forceDeletePassword;

    if (!isAdmin && !isForceDelete)
    {
        logger.LogWarning("DELETE /api/fattorini/ordini/{Id}: tentativo non autorizzato o password mancante", id);
        return Results.Unauthorized();
    }

    await ordersLock.WaitAsync();
    try
    {
        var index = orders.FindIndex(o => o.Id == id);
        if (index < 0)
        {
            logger.LogWarning("DELETE /api/fattorini/ordini/{Id}: ordine non trovato", id);
            return Results.NotFound(new { messaggio = $"Ordine {id} non trovato." });
        }

        var removed = orders[index];

        // Con la password admin si può consegnare solo un ordine già preso da un fattorino.
        // Con la password di cancellazione forzata questo controllo viene saltato.
        if (removed.Stato && !isForceDelete)
        {
            logger.LogWarning("DELETE /api/fattorini/ordini/{Id}: ordine non ancora preso in carico", id);
            return Results.Conflict(new { messaggio = $"L'ordine {id} non è stato preso in carico da nessun fattorino." });
        }

        orders.RemoveAt(index);
        try
        {
            await SaveOrdersAsync(ordersFilePath, orders, jsonOptions, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "DELETE /api/fattorini/ordini/{Id}: salvataggio fallito, rollback eseguito", id);
            orders.Insert(index, removed);
            throw;
        }

        if (isForceDelete)
            logger.LogWarning("DELETE /api/fattorini/ordini/{Id}: CANCELLAZIONE FORZATA con password speciale (stato ordine: {Stato})",
                id, removed.Stato ? "non preso in carico" : "in consegna");
        else
            logger.LogInformation("DELETE /api/fattorini/ordini/{Id}: ordine consegnato ed eliminato (password admin)", id);

        return Results.NoContent();
    }
    finally
    {
        ordersLock.Release();
    }
})
.WithName("ConsegnaOrdine")
.WithSummary("Ordine consegnato / cancellato")
.WithDescription("Elimina l'ordine con l'ID indicato (richiede header X-Admin-Password). Con la password admin l'ordine deve essere in consegna (altrimenti 409); con la password di cancellazione forzata può essere eliminato in qualsiasi stato.")
.Produces(StatusCodes.Status204NoContent)
.Produces(StatusCodes.Status401Unauthorized)
.Produces(StatusCodes.Status404NotFound)
.Produces(StatusCodes.Status409Conflict);

// Cambia lo stato di un ordine (true = disponibile, false = in consegna)
app.MapPut("/api/fattorini/ordini/{id:int}/stato", async (
    int id,
    OrderStatusRequest request,
    [FromHeader(Name = "X-Admin-Password")] string? password) =>
{
    if (password != adminPassword)
    {
        logger.LogWarning("PUT /api/fattorini/ordini/{Id}/stato: tentativo non autorizzato o password mancante", id);
        return Results.Unauthorized();
    }

    await ordersLock.WaitAsync();
    try
    {
        var index = orders.FindIndex(o => o.Id == id);
        if (index < 0)
        {
            logger.LogWarning("PUT /api/fattorini/ordini/{Id}/stato: ordine non trovato", id);
            return Results.NotFound(new { messaggio = $"Ordine {id} non trovato." });
        }

        var previous = orders[index];
        var updated = previous with { Stato = request.Stato };
        orders[index] = updated;

        try
        {
            await SaveOrdersAsync(ordersFilePath, orders, jsonOptions, logger);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PUT /api/fattorini/ordini/{Id}/stato: salvataggio fallito, rollback eseguito", id);
            orders[index] = previous;
            throw;
        }

        logger.LogInformation("PUT /api/fattorini/ordini/{Id}/stato: stato cambiato da {OldStato} a {NewStato}",
            id, previous.Stato, updated.Stato);
        return Results.Ok(updated);
    }
    finally
    {
        ordersLock.Release();
    }
})
.WithName("UpdateOrderStatus")
.WithSummary("Cambia lo stato di un ordine")
.WithDescription("Imposta il campo stato dell'ordine con l'ID indicato (richiede header X-Admin-Password; true = disponibile, false = in consegna). Restituisce 404 se l'ordine non esiste.")
.Produces<Order>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status401Unauthorized)
.Produces(StatusCodes.Status404NotFound);

app.Run();

async Task<List<MenuItem>> LoadMenuAsync(string filePath, JsonSerializerOptions options, ILogger log)
{
    if (!File.Exists(filePath))
    {
        log.LogWarning("File menu '{FilePath}' non trovato: creo un menu vuoto", filePath);
        await SaveMenuAsync(filePath, [], options, log);
        return [];
    }

    log.LogInformation("Caricamento menu da '{FilePath}'", filePath);

    List<MenuItem> items;
    try
    {
        var json = await File.ReadAllTextAsync(filePath);
        items = JsonSerializer.Deserialize<List<MenuItem>>(json, options)
            ?? throw new InvalidDataException($"Il file '{filePath}' contiene un menu JSON nullo.");
    }
    catch (Exception ex)
    {
        log.LogCritical(ex, "Impossibile caricare il menu da '{FilePath}'", filePath);
        throw;
    }

    var usedIds = new HashSet<int>();
    var nextId = items.Where(item => item.Id > 0).Select(item => item.Id).DefaultIfEmpty(0).Max();
    var hasUpdatedIds = false;

    for (var index = 0; index < items.Count; index++)
    {
        var item = items[index];
        if (item.Id > 0 && usedIds.Add(item.Id))
        {
            continue;
        }

        var oldId = item.Id;
        nextId = checked(nextId + 1);
        while (!usedIds.Add(nextId))
        {
            nextId = checked(nextId + 1);
        }

        items[index] = item with { Id = nextId };
        hasUpdatedIds = true;

        log.LogWarning("ID non valido o duplicato ({OldId}) per '{NomePiatto}': assegnato nuovo ID {NewId}",
            oldId, item.NomePiatto, nextId);
    }

    if (hasUpdatedIds)
    {
        log.LogInformation("Alcuni ID sono stati corretti: riscrivo il file menu");
        await SaveMenuAsync(filePath, items, options, log);
    }

    log.LogInformation("Menu caricato: {Count} piatti", items.Count);
    return items;
}

async Task SaveMenuAsync(string filePath, List<MenuItem> items, JsonSerializerOptions options, ILogger log)
{
    var temporaryFilePath = $"{filePath}.tmp";

    try
    {
        var json = JsonSerializer.Serialize(items, options);

        await File.WriteAllTextAsync(temporaryFilePath, json);
        File.Move(temporaryFilePath, filePath, overwrite: true);

        log.LogDebug("Menu salvato su '{FilePath}' ({Count} piatti)", filePath, items.Count);
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Errore durante il salvataggio del menu su '{FilePath}'", filePath);
        throw;
    }
}

async Task<List<Warehouse>> LoadWarehousesAsync(string filePath, JsonSerializerOptions options, ILogger log)
{
    if (!File.Exists(filePath))
    {
        log.LogCritical("File warehouse '{FilePath}' non trovato", filePath);
        throw new FileNotFoundException($"Il file '{filePath}' non esiste.", filePath);
    }

    try
    {
        var json = await File.ReadAllTextAsync(filePath);
        var items = JsonSerializer.Deserialize<List<Warehouse>>(json, options)
            ?? throw new InvalidDataException($"Il file '{filePath}' contiene un JSON nullo.");

        log.LogInformation("Warehouse caricati da '{FilePath}': {Count}", filePath, items.Count);
        return items;
    }
    catch (Exception ex)
    {
        log.LogCritical(ex, "Impossibile caricare i warehouse da '{FilePath}'", filePath);
        throw;
    }
}

async Task<List<Order>> LoadOrdersAsync(string filePath, JsonSerializerOptions options, ILogger log)
{
    if (!File.Exists(filePath))
    {
        log.LogWarning("File ordini '{FilePath}' non trovato: creo una lista vuota", filePath);
        await SaveOrdersAsync(filePath, [], options, log);
        return [];
    }

    try
    {
        var json = await File.ReadAllTextAsync(filePath);
        var items = JsonSerializer.Deserialize<List<Order>>(json, options)
            ?? throw new InvalidDataException($"Il file '{filePath}' contiene un JSON nullo.");

        log.LogInformation("Ordini caricati da '{FilePath}': {Count}", filePath, items.Count);
        return items;
    }
    catch (Exception ex)
    {
        log.LogCritical(ex, "Impossibile caricare gli ordini da '{FilePath}'", filePath);
        throw;
    }
}

async Task SaveOrdersAsync(string filePath, List<Order> items, JsonSerializerOptions options, ILogger log)
{
    var temporaryFilePath = $"{filePath}.tmp";

    try
    {
        var json = JsonSerializer.Serialize(items, options);
        await File.WriteAllTextAsync(temporaryFilePath, json);
        File.Move(temporaryFilePath, filePath, overwrite: true);

        log.LogDebug("Ordini salvati su '{FilePath}' ({Count} ordini)", filePath, items.Count);
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Errore durante il salvataggio degli ordini su '{FilePath}'", filePath);
        throw;
    }
}

// Converte il prezzo del menu (stringa) in decimal. Accetta "12.50", "12,50", "12,50 €".
// Se il formato non è chiaro (es. "1.234,50") restituisce false invece di indovinare.
static bool TryParsePrice(string? text, out decimal price)
{
    price = 0;
    if (string.IsNullOrWhiteSpace(text)) return false;

    var cleaned = text.Replace("€", "").Replace("EUR", "", StringComparison.OrdinalIgnoreCase)
        .Trim().Replace(',', '.');

    return decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out price)
        && price > 0;
}

// Controlla l'header "Authorization: Basic ..." con utente e password di Swagger.
static bool IsSwaggerAuthorized(HttpContext context, string expectedUser, string expectedPassword)
{
    // Se la password è vuota, Swagger resta chiuso a tutti
    if (string.IsNullOrEmpty(expectedPassword)) return false;

    var header = context.Request.Headers.Authorization.ToString();
    if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return false;

    string decoded;
    try
    {
        decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..].Trim()));
    }
    catch (FormatException)
    {
        return false;
    }

    var separator = decoded.IndexOf(':');
    if (separator < 0) return false;

    var user = decoded[..separator];
    var password = decoded[(separator + 1)..];

    // "&" (non "&&") per controllare sempre entrambi, senza rivelare quale dei due è sbagliato
    return FixedEquals(user, expectedUser) & FixedEquals(password, expectedPassword);
}

// Confronto a tempo costante, per evitare attacchi basati sui tempi di risposta
static bool FixedEquals(string a, string b) =>
    CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

record MenuItem(int Id, string NomePiatto, string Prezzo, string Descrizione, string ImmagineBase64);

record Warehouse(int Id, string Citta, double Latitudine, double Longitudine);

record MenuItemRequest(string NomePiatto, string Prezzo, string Descrizione, string ImmagineBase64);

record Coordinate(double Latitudine, double Longitudine);

// Quello che arriva dal client: solo ID e quantità
record OrderItemRequest(int IdPiatto, int Quantita);

// Quello che salviamo: nome e prezzo li prende il server dal menu
record OrderItem(int IdPiatto, string NomePiatto, int Quantita, decimal PrezzoUnitario);

// Stato: true = appena creato (disponibile), false = preso da un fattorino (in consegna)
record Order(int Id, string Citta, string Indirizzo, List<OrderItem> Piatti,
    Coordinate Warehouse, decimal Totale, string? RichiesteParticolari,
    string Intestatario, bool Stato = true);

record OrderRequest(string Citta, string Indirizzo, List<OrderItemRequest> Piatti,
    string? RichiesteParticolari, string Intestatario);

record OrderStatusRequest(bool Stato);
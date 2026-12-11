// OWNER: Teammate 1 (Seal workstream). The key custodian: a SEPARATE process that holds key K.
// It stores nothing and must never log request bodies. Spec: docs/IMPLEMENTATION_PLAN.md, "Custodian operations".

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(); // request bodies are never logged; keep it that way

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ekota-custodian" }));

// POST /seal/issue  {bucketLabel, reporterId, dataKey(base64)} -> {tag, x, y, wrappedDk(base64)}
// Header: X-Custodian-Token must equal CUSTODIAN_TOKEN. Key K = base64 CUSTODIAN_KEY (32 bytes).
app.MapPost("/seal/issue", () =>
{
    // TODO(seal): validate token, derive coefficients from K and the label, compute x and y,
    //             wrap the data key under HKDF(secret). Never return or log the secret.
    return Results.StatusCode(StatusCodes.Status501NotImplemented);
});

app.Run();

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

WebApplication app = builder.Build();

// Os endpoints de pedidos entram no sub-passo 0.4.
app.Run();

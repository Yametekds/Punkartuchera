using System.Globalization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Punkartuchera.UI;
using Punkartuchera.Web;

// La app está en español: el orden alfabético, las mayúsculas y las fechas no dependen del
// idioma del navegador. Va con el paquete de idioma de BlazorIcuDataFileName (csproj).
var spanish = CultureInfo.GetCultureInfo("es-ES");
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = spanish;
CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = spanish;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddPunkartucheraUi();

await builder.Build().RunAsync();

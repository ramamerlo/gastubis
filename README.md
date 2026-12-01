# 🐷 Gastubis

**Gastubis** es una aplicación de escritorio para Windows (C# / .NET 10 + WPF Blazor Hybrid + SQLite) pensada para controlar gastos personales y compartidos de forma simple, rápida y duradera en el tiempo — manejable tanto con **teclado** como con **mouse**.

## ✨ Funcionalidades principales

- **📋 Gastos del mes con desglose interno (Sub-gastos):** Creá gastos generales (ej. *"Compras del súper"*) y entrá con **Click** o <kbd>Enter</kbd> para cargar y consultar cada ítem específico adentro.
- **☑ Tilde de pago (`Pago` / `A pagar`):** Marcá con un click o con <kbd>Espacio</kbd> qué gastos ya están pagados y cuáles faltan pagar durante el mes, con filtros rápidos (*Todos / A pagar / Pagos*).
- **🔁 Gastos mensuales fijos:** Marcá gastos como *Alquiler* o *Internet* con `🔁` para que se repitan automáticamente mes a mes (arrancando como pendientes de pago cada nuevo mes).
- **🤝 Sueldos mes a mes y división justa:**
  - Cada mes tiene sus propios ingresos independientes (al iniciar un nuevo mes te pide cargar los sueldos de ese mes o traer los del mes anterior como base).
  - Todos los gastos del mes se descuentan automáticamente de los ingresos correspondientes.
  - Dividí cada gasto de forma **Equitativa (% según sueldo)**, en **Partes iguales (50/50)** o **Individual**, viendo el porcentaje y monto exacto de cada persona.
- **🏷️ Categorías guardadas y mini calendario:** Desplegable con tus categorías usadas (o tipeá una nueva para guardarla automáticamente) y selector visual de fechas con mini calendario.
- **🐷 Ahorros y objetivos (ARS / USD):** Ahorros libres o con meta individual, aporte inicial, historial de depósitos y retiros, participación por persona, cuota mensual sugerida y rendimiento estimado (TNA %).
- **📸 Shoots mensuales y calendario:** Guardá fotos congeladas (*Shoots*) de cualquier mes con sus sueldos y gastos para consultarlas en el tiempo.
- **⏳ Reservas futuras:** Anticipá gastos futuros y convertilos a pagados cuando se concreten.

## 🏛️ Arquitectura y Tecnologías

- **Lenguaje / Runtime:** C# · .NET 10 (`net10.0-windows10.0.19041.0`)
- **Interfaz de escritorio:** WPF + Blazor Hybrid (`Microsoft.AspNetCore.Components.WebView.Wpf` / WebView2) — sin servidor web ni puertos locales.
- **Base de datos:** SQLite con Entity Framework Core (`Microsoft.EntityFrameworkCore.Sqlite`).
- **Persistencia de datos de usuario:** Todos los datos locales se almacenan en `%LocalAppData%\Gastubis\gastubis.db` (fuera de la carpeta de instalación para mantener tus datos intactos ante actualizaciones).

## 🚀 Compilar y ejecutar desde el código fuente

Requisitos:
- Windows 10 / 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- WebView2 Runtime (incluido por defecto en Windows 10/11)

```powershell
# Compilar y ejecutar
dotnet run --project Gastubis.csproj

# Publicar ejecutable Release (win-x64)
dotnet publish Gastubis.csproj -c Release -r win-x64 --self-contained false -o publish/win-x64
```

## 📦 Instalador y Releases

El proyecto incluye el script de **Inno Setup** en [`installer/Gastubis.iss`](installer/Gastubis.iss) y el flujo automático de **GitHub Actions** en [`.github/workflows/release.yml`](.github/workflows/release.yml) que compila `Gastubis.exe`, genera el instalador `Gastubis-Setup-vX.Y.Z.exe` y lo publica automáticamente en GitHub Releases al crear un tag `v*`.

# YahuiSys — Auditoría y Diagnóstico de Equipos

**YahuiSys** es una suite de auditoría, diagnóstico e inventario para Windows desarrollada en **C# y WPF (.NET)** por **Mixteco Studio**. Recopila en paralelo información clave de seis áreas del sistema y exporta los resultados consolidados a reportes estructurados en **Excel (`.xlsx`)**.

---

## Características principales

* **Mi PC:** Nombre del equipo, dominio, direcciones MAC (Ethernet, Wi-Fi, Bluetooth), fabricante, modelo, serie de BIOS, sistema operativo, RAM, discos/volúmenes y escaneo profundo opcional de `C:\Windows` y perfiles en `C:\Users` (con limpieza segura de caché y temporales).
* **Software:** Auditoría de programas instalados y rastros en el sistema.
* **Hardware:** Detección de componentes y dispositivos conectados.
* **Procesos:** Listado de procesos en ejecución.
* **Salud:** Diagnóstico general del estado del equipo.
* **Red:** Consulta de adaptadores, direcciones MAC, topología y escaneo de red.
* **Exportación a Excel (`.xlsx`):** Genera un libro consolidado únicamente con las pestañas recopiladas.

---

## Requisitos

* **Sistema operativo:** Windows 10 / Windows 11 (64 bits).
* **Permisos:** Se ejecuta con privilegios de administrador para consultar información completa de hardware, WMI y limpieza segura de temporales.
* *(Opcional)* **TShark / Wireshark** para las funciones avanzadas de análisis de paquetes de red.

---

## Descarga y uso

1. Ve a la sección de [**Releases**](https://github.com/Kruzzito/YahuiSys/releases) y descarga la versión más reciente.
2. Ejecuta `YahuiSys.exe` (acepta el aviso de permisos de administrador de Windows).
3. Pulsa el botón de **Recopilar todo** (esquina inferior derecha) o actualiza individualmente cada pestaña.
4. Pulsa el botón de **Exportar a Excel** para guardar tu reporte `.xlsx`.

---

## Créditos y librerías de terceros

Agradecimientos y atribución a los proyectos y creadores utilizados en **YahuiSys**:

* **[TShark / Wireshark](https://www.wireshark.org/)** — Análisis de tráfico y paquetes de red (*GPLv2*).
* **[Lucide Icons](https://lucide.dev/)** — Iconografía vectorial utilizada en la interfaz (*ISC License*).
* **[ClosedXML](https://github.com/ClosedXML/ClosedXML) / .NET Runtime** — Generación de reportes `.xlsx` y plataforma de ejecución (*MIT License*).
* **WMI / `System.Management`** — Consultas de inventario, BIOS y hardware en Windows (*Microsoft*).

---

## Reportar un problema o sugerencia

Si encuentras un error o tienes una propuesta de mejora, abre un ticket en la pestaña de [**Issues**](https://github.com/Kruzzito/YahuiSys/issues).

---

## Licencia

**YahuiSys** © 2026 **[Mixteco Studio](https://mixtecostudio-41581.web.app/)**.  
Se permite su uso gratuito, **no se permite modificarlo ni lucrar con él** sin autorización previa de Mixteco Studio, y es obligatorio otorgar los créditos correspondientes. Consulta el archivo [`LICENSE`](LICENSE) para más detalles.

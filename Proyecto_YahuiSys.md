# Proyecto_YahuiSys.md

## Resumen del Proyecto
- **Nombre:** YahuiSys — Auditoría de Equipos
- **Framework:** `net10.0-windows`
- **IDE:** Visual Studio 2026
- **UI Framework:** WPF (Windows Presentation Foundation)
- **Arquitectura:** Modular y separada por capas:
  - `Assets/`: recursos embebidos (`Images/logoyahuisys.png`).
  - `Models/`: modelos de datos de auditoría, resúmenes y snapshots por pestaña.
  - `Services/`: recolección bajo demanda (WMI, Registro de Windows, sistema de archivos, red, LLDP/CDP vía TShark), limpieza segura y exportación selectiva a Excel.
  - `UI/Tabs/`: controles de usuario (`UserControl`) independientes por cada pestaña de auditoría.
  - `Utils/`: funciones auxiliares compartidas (`SystemFormatHelper.cs`).

---

## Pestañas y Funcionalidades Implementadas
1. **Mi PC (`UI/Tabs/MiPcTab.xaml`):**
   - Carga bajo demanda mediante el botón de actualizar para inicio instantáneo de la aplicación.
   - Información general del equipo, BIOS, tiempo activo y direcciones MAC (Ethernet, Wi-Fi y Bluetooth).
   - Memoria RAM con barra unificada (Total, En uso y Libre) y detalle de módulos físicos.
   - Almacenamiento (discos físicos, unidades USB y volúmenes lógicos).
   - Carpeta del sistema (`C:\Windows`) y carpetas de usuarios en KB con limpieza segura de temporales y caché.
2. **Software (`UI/Tabs/SoftwareTab.xaml`):**
   - Buscador rápido en tiempo real para programas instalados y rastros.
   - Tabla de programas instalados con desinstalación (normalizando comandos `MsiExec /I` a `/X`).
   - Detección blindada de rastros de software desinstalado cruzada contra `InstallLocation`, servicios de Windows y procesos activos.
3. **Hardware (`UI/Tabs/HardwareTab.xaml`):**
   - Resumen de CPU, Tarjeta Madre y GPU, tabla de componentes internos y listado filtrable de dispositivos PnP e historial USB.
4. **Procesos (`UI/Tabs/ProcesosTab.xaml`):**
   - Procesos activos ordenados por consumo de memoria (Working Set) con buscador por nombre, PID, ventana o ruta.
5. **Salud (`UI/Tabs/SaludTab.xaml`):**
   - Diagnóstico preventivo (Uptime, batería, plan de energía, espacio en disco, entradas de inicio, servicios detenidos, errores recientes y `%TEMP%`), recomendaciones de mantenimiento físico y accesos directos a herramientas del sistema.
6. **Red (`UI/Tabs/RedTab.xaml`):**
   - Direcciones MAC principales e IP activa, descubrimiento de nodo de conexión (Switch, Puerto, MDF/IDF y VLAN mediante LLDP/CDP en interfaces físicas con TShark y respaldo SNMP/Registro) y escáner IP de subred con resolución ARP/DNS.
7. **Exportación Selectiva a Excel (`MainWindow.xaml` + `Services/ExcelExportService.cs`):**
   - Botón flotante animado en la esquina inferior derecha.
   - Exporta exclusivamente las hojas correspondientes a las pestañas donde se haya recopilado información (`Mi PC`, `Software`, `Hardware`, `Procesos`, `Salud`, `Red`).
   - Pantalla de carga temática con animación de Pac-Man comiendo pac-dots hacia un fantasma y rotación de 30 frases cómicas.
# Spin GCS Hardware Specification & Interface Boundary

## 1. Overview and Signal Chain
Spin GCS is designed to interface with precision industrial displacement pencil probes, specifically the **Marposs H10** analog half-bridge probe and compatible LVDT/half-bridge sensors.

```
+---------------------+         +----------------------------+         +---------------------+
|  Marposs H10 Probe  |         |   Interface Box            |         |  Industrial PC      |
|  (Analog 1/2 Bridge)| ------->|   - Carrier excitation     | ------->|  (Spin GCS Core)    |
|  - ~3 mm range      | Analog  |   - Demodulation & A/D     | Digital |  - IProbeDriver     |
|  - 8 mm shank       | Signal  |   - Multi-channel mux      | Link    |  - Acquisition Task |
|  - Sub-micron sens. |         |   - Comm link: Serial/USB  |         |  - Calibration Math |
+---------------------+         +----------------------------+         +---------------------+
```

### The Physical Probe (Marposs H10)
* **Type**: Half-bridge (inductive LVDT-derivative) pencil probe.
* **Mechanical Dimensions**: Standard 8 mm shank diameter.
* **Travel Range**: Approximately ±1.5 mm to ±2.0 mm (nominal 3 mm to 4 mm total measuring stroke).
* **Electrical Interface**: Passive inductive coils requiring AC carrier excitation (typically 5 kHz to 13 kHz).
* **Direct PC Connectivity**: **None**. It cannot connect directly to USB, RS-232, or Ethernet without an active signal conditioner / digitizer.

---

## 2. The Interface Box (Digitizer / Conditioner)
The intermediate interface box excites the analog probe, demodulates the returned AC carrier wave, converts the physical voltage into digital counts or calibrated dimensional units, and transmits the readings to the PC.

### Information Required from Hardware Manual
The exact interface box make and model is pending user supply of the official documentation. The following parameters **must not be guessed or fabricated** and are managed as configurable profile settings:

| Parameter | Current Status | Required Detail | Placeholder in Profile |
| :--- | :--- | :--- | :--- |
| **Physical Transport** | Unknown | USB Virtual COM, RS-232, RS-485, TCP/IP Ethernet, or USB HID | Configurable in Device profile |
| **Comm Parameters** | Unknown | Baud rate (9600–115200), Parity (N/E/O), Data bits (7/8), Stop bits (1/2) | Default `9600, 8, N, 1` placeholder |
| **Protocol Framing** | Unknown | ASCII text with delimiter (CR, LF, CRLF) vs Binary packet with sync byte | Configurable regex or byte offset |
| **Command Mode** | Unknown | Polled (Host sends read command) vs Streamed (Free-running continuous stream) | Configurable polling interval or continuous mode |
| **Data Format** | Unknown | ASCII decimal string, signed 16-bit integer, 32-bit integer, IEEE float | Configurable data type parser |
| **Endianness** | Unknown | Big-Endian (Motorola) vs Little-Endian (Intel) | Configurable word/byte order |
| **Scaling & Unit** | Unknown | Direct engineering units (mm, µm) vs Raw ADC counts vs Volts | Configurable multiplier and offset |
| **Channel Multiplexing** | Unknown | Single command queries all channels vs Discrete per-channel command syntax | Multi-input address mapping |
| **Checksum / CRC** | Unknown | None, XOR / LRC checksum, CRC-16, or CRC-32 | Configurable validation rule |

---

## 3. Interface Box Driver Architecture (`InterfaceBoxDriver`)
To guarantee compatibility with any interface box once the manual is supplied:
1. **Profile-Driven Configuration**: All communication and parsing logic is specified in a structured JSON profile (`*.boxprofile.json`), not hard-coded in C#.
2. **Built-in Mock Interface Box**: Software-based loopback emulator simulating the profile over virtual serial or TCP loopback for complete hardware-free testing.
3. **Protocol Analyser**: Dedicated engineering view in Spin GCS to view live hex/ASCII TX/RX streams and validate profile parsing against live probe responses.

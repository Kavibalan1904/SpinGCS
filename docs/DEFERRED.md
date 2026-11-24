# Spin GCS Deferred Items & Stage 2 Backlog

This document tracks all features, capabilities, and non-blocking enhancements intentionally deferred from the current phase to later phases or Stage 2, per project quality rules.

## Completed in Phase 1 (Core & Drivers)
- Concrete driver implementations (`SimulatorDriver`, `ModbusDriver`, `SerialAsciiDriver`, `InterfaceBoxDriver`)
- Hardware Mock Interface Box emulator
- Protocol Analyser screen implementation
- EF Core database migrations & SQLite repository concrete implementations
- High-frequency 8-channel 50 Hz acquisition pipeline

## Completed in Phase 2 (Calibration & Devices)
- Two-point calibration wizard workflow (Low/High Masters with $N$-sample noise averaging)
- Probe nominal sensitivity deviation validation and rejection
- Multi-point linearity interpolation table calculation
- Expiration rules and due-date status tracking (Active, Expiring Soon, Expired)
- Supervisor override workflow with reason prompt and audit trail record
- Daily Quick Zero / Preset action with offset recalculation and audit logging
- Device & Channel management service with live signal probe test before saving

## Completed in Phase 3 (Parts & Live Measurement)
- Part programs & Characteristic CRUD with USL / LSL tolerance limits and channel mapping
- Strict tolerancing validation (LSL < USL, Nominal inside limits, channel uniqueness)
- Three-tier status classification logic (OK, Warning, Reject)
- Live measurement screen with multi-channel tiles, tabular readouts, and tolerance bargraphs
- Batch management workflow (Lot, Shift, User, Start/End batch)
- Synchronized multi-channel subgroup capture with latency spread tracking and calibration ID linking
- Expiry gating: blocks measurement if calibration is expired without supervisor override

## Deferred to Phase 4 (SPC)
- Control chart rendering via ScottPlot 5
- Full Western Electric / Nelson run rules evaluation engine
- Control limit freezing and supervisor recalculation audit flow

## Deferred to Phase 5 (Reports, Users, Audit)
- PDF report generation via QuestPDF
- Role-based authorization policies (Operator, Supervisor, Admin)
- Database automated daily backup and manual restore in Settings

## Deferred to Stage 2 (Architectural Hooks Reserved)
- Dynamic external driver plug-in loading (reflection / MEF / plug-in folder)
- Multi-channel algebraic formula evaluation (`FormulaJson`)
- External enterprise export plug-ins (Q-DAS ASCII / AQDEF, MES, ERP REST APIs)
- Industrial fieldbus / PLC I/O discrete event triggers (OPC UA, Siemens S7, EtherNet/IP)
- Microsoft SQL Server enterprise database provider swap
- Multi-station network clustering and central database synchronization
- Gauge R&R (Measurement System Analysis)
- Marposs digital probes (DigiCrown / Red Crown / USB direct digital probes)

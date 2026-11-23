# Spin GCS Deferred Items & Stage 2 Backlog

This document tracks all features, capabilities, and non-blocking enhancements intentionally deferred from the current phase to later phases or Stage 2, per project quality rules.

## Deferred to Phase 1 (Core & Drivers)
- Concrete driver implementations (`SimulatorDriver`, `ModbusDriver`, `SerialAsciiDriver`, `InterfaceBoxDriver`)
- Hardware Mock Interface Box emulator
- Protocol Analyser screen implementation
- EF Core database migrations & SQLite repository concrete implementations
- High-frequency 8-channel 50 Hz acquisition pipeline

## Deferred to Phase 2 (Calibration & Devices)
- Multi-point linearity interpolation table parsing
- Two-point calibration wizard view & workflow
- Due-date enforcement dialogs and supervisor override logic
- Daily zero / preset quick action

## Deferred to Phase 3 (Parts & Live Measurement)
- Batch start/stop dialogs (lot, shift, operator)
- Live measurement tiles with tabular large readouts and bargraphs
- Subgroup capture calculation and synchronized multi-channel latching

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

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

## Completed in Phase 4 (SPC Maths & Charts)
- Pure SPC maths library (`SpinGCS.Spc`): $\bar{X}$-$R$ ($n = 2\dots10$), $I$-$MR$ ($n=1$), Standard Deviation (Within & Overall), Histogram binning with normal distribution curve fitting
- Exact ASTM/ISO control chart factors ($A_2, D_3, D_4, d_2$) and individuals $2.66 \bar{MR}$
- Process capability indices: $C_p, C_{pk}, P_p, P_{pk}$ with upper/lower one-sided capability analysis
- Full Western Electric & Nelson Run Rules (Rules 1 through 8: 3$\sigma$ exceedance, 9 on one side, 6 trending, 14 alternating, 2 of 3 in Zone A, 4 of 5 in Zone B, 15 stratification in Zone C, 8 mixture with none in Zone C)
- Chronic measurement aggregation & subgrouping service (`ISpcAnalysisService`, `SpcAnalysisService`)
- Interactive Charts UI with Part/Characteristic selector, Capability KPI cards ($C_p, C_{pk}, P_p, P_{pk}$), Control limit cards, and Nelson Run Rule violation log

## Completed in Phase 5 (Reports, Users, Audit & Persistence)
- QuestPDF inspection certificate report generator (`IReportService`, `ReportService`)
- ISO 8601 UTC CSV export for batch measurements and characteristic history
- Argon2id cryptographic password hasher (`Argon2idPasswordHasher`)
- Role-based authorization and user management service (`IAuthService`, `AuthService`) with Operator, Supervisor, Admin hierarchy
- Append-only security and calibration audit log service (`IAuditService`, `AuditService`) with filterable query interface
- Online atomic SQLite database snapshot backup via `VACUUM INTO` and `PRAGMA integrity_check` verification (`SqliteBackupService`)
- Interactive Reports view, Audit log view, and Settings & Administration view in WPF

## Deferred to Stage 2 (Architectural Hooks Reserved)
- Dynamic external driver plug-in loading (reflection / MEF / plug-in folder)
- Multi-channel algebraic formula evaluation (`FormulaJson`)
- External enterprise export plug-ins (Q-DAS ASCII / AQDEF, MES, ERP REST APIs)
- Industrial fieldbus / PLC I/O discrete event triggers (OPC UA, Siemens S7, EtherNet/IP)
- Microsoft SQL Server enterprise database provider swap
- Multi-station network clustering and central database synchronization
- Gauge R&R (Measurement System Analysis)
- Marposs digital probes (DigiCrown / Red Crown / USB direct digital probes)

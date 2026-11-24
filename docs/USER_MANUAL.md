# Spin GCS User Manual

## 1. Introduction
Spin GCS is a precision dimensional gauge control and statistical process control application for industrial inspection workstations.

## 2. Navigation Overview
The application interface is organized into a quiet, high-contrast left navigation rail:
* **Measure**: Live dimensional readout tiles with tolerance bar graphs, subgroup acquisition controls, and batch execution.
* **Charts**: Real-time statistical process control charts including X-bar & R charts, I-MR charts, and capability histograms.
* **Parts**: Part program editor, characteristic tolerance definitions (Nominal, USL, LSL, Warning limits), and subgroup sizing.
* **Calibration**: Channel calibration wizard, two-point master calibration (Low/High), quick zero/preset, and calibration due-date enforcement.
* **Devices**: Hardware device configuration (Simulator, Modbus, Serial ASCII, Interface Box), channel mapping, live signal diagnostic test, and Protocol Analyser with live Hex/ASCII traffic stream and profile parser tester.
* **Reports**: Batch summary reporting, measurement export (CSV), and PDF inspection certificate generation.
* **Audit**: Immutable, tamper-evident audit log viewing all user actions, security events, and configuration modifications.
* **Settings**: User management, system preferences, theme selection (Light/Dark), database backup and restore.

## 3. Keyboard Navigation
* `Alt + 1`: Navigate to Measure
* `Alt + 2`: Navigate to Charts
* `Alt + 3`: Navigate to Parts
* `Alt + 4`: Navigate to Calibration
* `Alt + 5`: Navigate to Devices
* `Alt + 6`: Navigate to Reports
* `Alt + 7`: Navigate to Audit
* `Alt + 8`: Navigate to Settings
* `Space / Enter`: Capture measurement trigger in Measure view


## 4. Calibration Management & Wizard (Phase 2)
Spin GCS features a guided calibration wizard and strict due-date enforcement to ensure dimensional measurement integrity:

### 4.1 Two-Point Master Calibration Wizard
1. **Select Channel**: Navigate to `Calibration` (or press `Alt + 4`) and select the probe channel to calibrate.
2. **Low Master Capture**:
   - Insert the Low Setting Master standard (e.g., `0.0000 mm` datum ring or block) into the fixture.
   - Enter the known certified true master value.
   - Click **Capture Low Master**. The system captures an average of $N$ consecutive raw samples (default 20 samples) to eliminate high-frequency noise.
3. **High Master Capture**:
   - Insert the High Setting Master standard (e.g., `+2.0000 mm` or full-span master block).
   - Enter the certified master dimension.
   - Click **Capture High & Compute**.
4. **Validation & Review**:
   - The wizard computes:
     $$\text{Gain} = \frac{t_{\text{high}} - t_{\text{low}}}{r_{\text{high}} - r_{\text{low}}}$$
     $$\text{Offset} = r_{\text{low}} - \frac{t_{\text{low}}}{\text{Gain}}$$
   - **Nominal Sensitivity Check**: The calculated Gain is verified against the probe's nominal sensitivity. If deviation exceeds the configured limit (e.g., $\pm 10\%$), calibration is rejected with a clear explanation.
   - Set the validity period (default 90 days) and click **Accept & Save Calibration**.

### 4.2 Quick Zero / Preset
For daily setup without full two-point span calibration:
- Place the probe on the setting master.
- Enter the reference dimension (e.g. `0.0000 mm`) in the **Quick Zero / Preset Target** box.
- Click **Apply Quick Zero**.
- The system adjusts the offset:
  $$\text{Offset}_{\text{new}} = r_{\text{current}} - \frac{t_{\text{target}}}{\text{Gain}}$$
- Every Quick Zero event is permanently logged with user ID and timestamp to the tamper-evident audit trail.

### 4.3 Due-Date Enforcement & Supervisor Override
- Probes with active calibrations display green status badges.
- Probes within 7 days of expiration display warning badges (**EXPIRING SOON**).
- Probes whose calibration has expired display red badges (**EXPIRED**). Measurements are blocked by default.
- If an urgent production run must continue before recalibration, a user with **Supervisor** or **Admin** role can authorize an override by providing a mandatory engineering reason. The override is stamped into the audit log.

## 5. Hardware Device & Channel Setup
- **Live Signal Test**: Verify probe signal wiring and raw readings directly in the UI before saving channel parameters.
- **Protocol Analyser**: Inspect live ASCII and hexadecimal traffic from interface boxes and verify JSON profiles with live parsing tests.


## 6. Part Programs & Tolerancing (Phase 3)
Navigate to `Parts` (`Alt + 3`) to configure dimensional specifications and channel mappings:
- **Part Catalog**: Create and maintain part drawings and revisions (e.g. `Spindle Bushing`, Revision `A`, Drawing `DWG-1000`).
- **Characteristics & Tolerances**:
  - Assign each characteristic to an independent probe channel.
  - Enter tolerances either directly as **USL / LSL** or via **Nominal ± Upper / Lower Tolerance**; Spin GCS automatically calculates and stores standard USL/LSL boundaries.
  - Subgroup size is configurable from $n = 1$ (individual piece inspection) up to $n = 10$.
  - Configurable Warning limit threshold (default $80\%$ of half-tolerance from nominal).
- **Validation Rules**:
  - Enforces $\text{LSL} < \text{USL}$ and $\text{LSL} \le \text{Nominal} \le \text{USL}$.
  - Enforces probe channel uniqueness across characteristics within the same part program.

## 7. Live Measurement Screen & Operator Inspection (Phase 3)
Navigate to `Measure` (`Alt + 1`):
1. **Operator Workflow**:
   - Select the active **Part Program** from the dropdown menu.
   - Enter **Lot Number** and **Shift** identifier.
   - Click **Start Batch**.
2. **Measurement Readout Tiles**:
   - Each characteristic displays a high-contrast tile with its nominal value, specification limits ($\text{LSL} / \text{USL}$), and live tabular-figure readout.
   - Dynamic color-coded status badges:
     - **OK** (Green): Value within the $80\%$ warning band.
     - **WARN** (Amber): Value beyond $80\%$ of half-tolerance but within spec limits.
     - **REJECT** (Red): Value exceeding $\text{USL}$ or below $\text{LSL}$.
     - **FAULT** (Red): Sensor cable break, saturation, or communication timeout.
   - Visual tolerance bar graph indicating position between $\text{LSL}$ ($0\%$) and $\text{USL}$ ($100\%$).
3. **Synchronized Subgroup Capture**:
   - Click **CAPTURE** or press `Space` / `Enter`.
   - The acquisition engine simultaneously latches the readings across all assigned channels in the same scan cycle, calculates subgroup mean ($\bar{X}$) and range ($R$), records the timestamp spread (in microseconds), and permanently saves each measurement linked to its verified calibration ID.
   - Measurement capture is strictly prevented if any assigned probe's calibration has expired unless a supervisor override has been authorized in the audit log.

---

## 8. Statistical Process Control (SPC) & Process Capability

The **Charts** workspace provides comprehensive Statistical Process Control analysis for all captured measurements.

### 8.1 Selecting Characteristic for Analysis
1. Navigate to the **Charts** view on the navigation rail.
2. Choose the desired **Part Program** from the dropdown menu.
3. Choose the specific **Characteristic** to analyze.
4. The system automatically queries the active batch or recent measurement history (up to 200 readings) and formats subgroups according to the characteristic's configured `SubgroupSize` ($n$).

### 8.2 Control Charts ($\bar{X}$-$R$ and $I$-$MR$)
- **$\bar{X}$-$R$ Chart ($n \ge 2$)**:
  - Subgroup means ($\bar{X}$) and subgroup ranges ($R$) are plotted against statistical control limits:
    $$\text{UCL}_{\bar{X}} = \bar{\bar{X}} + A_2 \bar{R}, \quad \text{LCL}_{\bar{X}} = \bar{\bar{X}} - A_2 \bar{R}$$
    $$\text{UCL}_R = D_4 \bar{R}, \quad \text{LCL}_R = D_3 \bar{R}$$
  - Standard factors ($A_2, D_3, D_4, d_2$) are automatically applied based on subgroup size $n \in [2, 10]$.
- **$I$-$MR$ Chart ($n = 1$)**:
  - Individual readings and consecutive moving ranges are plotted against control limits:
    $$\text{UCL}_I = \bar{X} + 3 \frac{\bar{MR}}{d_2} = \bar{X} + 2.66 \bar{MR}, \quad \text{LCL}_I = \bar{X} - 2.66 \bar{MR}$$
    $$\text{UCL}_{MR} = 3.267 \bar{MR}, \quad \text{LCL}_{MR} = 0$$

### 8.3 Process Capability Metrics ($C_p, C_{pk}, P_p, P_{pk}$)
- **Potential Capability ($C_p, C_{pk}$)**: Evaluated against within-subgroup variation $\sigma_{\text{within}} = \frac{\bar{R}}{d_2}$:
  $$C_p = \frac{\text{USL} - \text{LSL}}{6 \sigma_{\text{within}}}$$
  $$C_{pk} = \min\left(\frac{\text{USL} - \bar{\bar{X}}}{3 \sigma_{\text{within}}}, \frac{\bar{\bar{X}} - \text{LSL}}{3 \sigma_{\text{within}}}\right)$$
- **Overall Performance ($P_p, P_{pk}$)**: Evaluated against total sample standard deviation $s$:
  $$P_p = \frac{\text{USL} - \text{LSL}}{6 s}$$
  $$P_{pk} = \min\left(\frac{\text{USL} - \bar{X}}{3 s}, \frac{\bar{X} - \text{LSL}}{3 s}\right)$$
- **Target Guidelines**:
  - $C_{pk} \ge 1.33$: Capable industrial process.
  - $C_{pk} < 1.00$: Incapable process producing out-of-tolerance parts; requires tool adjustment or centering.

### 8.4 Western Electric & Nelson Run Rules
The SPC engine continuously monitors all subgroup points and flags non-random behavior across 8 standardized run rules:
1. **Rule 1**: One point beyond Zone A ($> 3\sigma$ from center line).
2. **Rule 2**: Nine consecutive points on the same side of the center line (process shift / offset).
3. **Rule 3**: Six consecutive points steadily increasing or decreasing (tool wear / drift).
4. **Rule 4**: Fourteen consecutive points alternating up and down (systematic oscillation / alternation).
5. **Rule 5**: Two out of three consecutive points in Zone A or beyond ($> 2\sigma$ on the same side).
6. **Rule 6**: Four out of five consecutive points in Zone B or beyond ($> 1\sigma$ on the same side).
7. **Rule 7**: Fifteen consecutive points in Zone C on either side of the center line (stratification / over-control).
8. **Rule 8**: Eight consecutive points with none in Zone C (mixture / bi-modal distribution).

Violations are highlighted in high-contrast amber/red badges and detailed in the Run Rule Diagnostics table with point index, timestamp, and rule description.

---

## 9. Inspection Reports & Data Export

The **Reports** workspace enables generating formal dimensional inspection certificates and standard CSV data exports.

### 9.1 PDF Inspection Certificate Generation
1. Navigate to the **Reports** workspace from the navigation rail.
2. Select the completed or active **Batch** from the dropdown menu.
3. Review the on-screen batch summary card:
   - Part information: Drawing Ref, Revision.
   - Batch & Shift: Lot, Shift, Inspector.
   - Sample volume: Total Measured Units.
   - Conformity statistics: OK, Warning, and Reject counts.
4. Click **Generate PDF**. The system renders a certified PDF report using the QuestPDF engine and saves it to the `Reports/` directory.
5. The generated PDF includes:
   - Official industrial certificate header with UTC timestamp and batch identifier.
   - Comprehensive characteristic summary table (Nominal, Spec Range, Mean, Sample Std Dev, $C_p$, $C_{pk}$, and Pass/Warning/Reject verdicts).
   - Traceability statement referencing calibrated probe IDs and tamper-evident audit storage.

### 9.2 CSV Data Export
- Click **Export CSV** on the Reports screen to export full measurement records for the selected batch.
- Output format: Invariant culture, comma-separated with quoted strings and ISO 8601 UTC timestamps:
  `MeasurementId,BatchId,Lot,Shift,PartName,CharacteristicId,CharacteristicName,Value,Status,SubgroupNo,CalibrationId,TimestampUtc`

---

## 10. User Accounts, Roles & Security

Spin GCS implements role-based access control (RBAC) and Argon2id password hashing to secure operational settings.

### 10.1 Role Hierarchy
- **Operator**:
  - Live measurement execution.
  - Two-point probe calibration (using unexpired masters).
  - Viewing SPC charts and batch summaries.
- **Supervisor**:
  - All Operator capabilities.
  - Overriding expired calibrations with mandatory audit reason logging.
  - Creating and modifying Part programs and tolerance limits.
  - Reviewing the security and calibration audit log.
- **Administrator**:
  - All Supervisor capabilities.
  - User management (creating users, toggling active status, password resets).
  - Hardware device and channel driver configuration.
  - Triggering database backups and running database integrity checks.

### 10.2 Cryptographic Password Storage
- Passwords are never stored in plaintext.
- Hashing is performed using **Argon2id** (`Konscious.Security.Cryptography.Argon2`) with 64 MB memory cost, 3 iterations, and 2 degrees of parallelism.
- Stored format: `$argon2id$v=19$m=65536,t=3,p=2$<salt-base64>$<hash-base64>`.

---

## 11. System Audit Trail & Database Maintenance

### 11.1 Append-Only Audit Trail
- The **Audit** workspace provides a tamper-evident, append-only record of all critical system actions.
- Logged actions include: User creation, password updates, user activation/deactivation, part program modifications, calibration captures, and calibration expiry overrides.
- Each entry records: UTC timestamp, User ID, Action, Entity Type, Entity ID, and JSON diffs of changes.
- Quick filtering allows filtering by Entity Type (e.g. `User`, `Channel`, `Part`) and Action name.

### 11.2 Online Database Backup & Integrity Check
- **Online Backup**: Administrators can click **Backup Database Now** in the **Settings** workspace. The system creates an atomic SQLite snapshot using `VACUUM INTO` into the `Backups/` directory without interrupting live probe acquisition.
- **Integrity Check**: Administrators can run **Verify Integrity** to execute SQLite's `PRAGMA integrity_check`, ensuring file structure, index pages, and B-trees are 100% intact.

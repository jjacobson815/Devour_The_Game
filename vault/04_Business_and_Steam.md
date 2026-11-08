# 04 - Business and Steam Launch Checklist

> **Parent Document:** [[00_Dashboard]]  
> **Related Documents:** [[01_Pitch_and_Scope]] | [[03_Technical_Architecture]]

---

## 1. Legal Entity & LLC Formation Checklist

Before signing the Steam Distribution Agreement, the legal entity name must match your tax and bank records **character-for-character** (Valve rejects mismatched personal/DBA names).

- [ ] **Determine Studio Legal Name:** `[PLACEHOLDER: Legal Studio Name, e.g., Example Studios LLC]`
- [ ] **Conduct Title Trademark Search:**
  - [ ] Search USPTO TESS / TMView for *"Accretion"* in International Class 009 / 041 (Video Games).
  - [x] **Critical Market Note:** An existing commercial Steam horror game is titled ***DEVOUR*** (AppID `1274570`). Resolved by selecting the distinct primary commercial title ***Accretion***.
- [ ] **File Articles of Organization (LLC):**
  - [ ] Select state of formation (**Home State of Residence LLC** recommended to avoid dual foreign-entity franchise taxes).
  - [ ] Designate Registered Agent.
  - [ ] File Articles of Organization with the Secretary of State and store certified copy.
- [ ] **Draft & Sign Operating Agreement:**
  - [ ] Define equity split, IP assignment (assigning all *Accretion* code, art, and vault docs in `./` and `../Game/` to the LLC), and decision authority (**Single-Member LLC** default, or Multi-Member if co-founders are added).
- [ ] **Obtain Federal EIN (Employer Identification Number):**
  - [ ] Apply online for free via the official IRS portal (`irs.gov`).
  - [ ] Save the IRS CP 575 confirmation letter (required for business banking and Steamworks tax verification).

---

## 2. Business Banking & Financial Setup Checklist

- [ ] **Open Dedicated Business Checking Account:**
  - [ ] Bring Articles of Organization, EIN confirmation letter (CP 575), Operating Agreement, and government ID.
  - [ ] Confirm the bank supports **ACH / Domestic Wire** and **International SWIFT transfers** (for USD payouts from Valve Corporation).
- [ ] **Obtain Business Debit / Credit Card:**
  - [ ] Use exclusively for business expenses (Steam Direct fee, software licenses, asset commissions) to maintain the corporate veil.
- [ ] **Set Up Bookkeeping & Tax Tracking:**
  - [ ] Track R&D / deductible indie development expenses (**Wave Accounting / QuickBooks Simple Start** + dedicated business checking feed).

---

## 3. Steamworks Partner Onboarding & Steam Direct Checklist

- [ ] **Create / Link Steam Account for Partner Admin:**
  - [ ] Enable Steam Guard Mobile Authenticator (mandatory for Steamworks partner accounts).
- [ ] **Complete Steamworks Partner Registration:**
  - [ ] Enter exact LLC Legal Name and physical business address (no P.O. boxes).
  - [ ] Sign the Steam Distribution Agreement and NDA.
- [ ] **Complete Tax & Banking Interviews:**
  - [ ] Submit digital W-9 (US LLC) using the LLC's EIN.
  - [ ] Enter LLC business checking routing and account numbers.
  - [ ] Wait for identity, bank, and tax verification approval (typically 2–7 business days).
- [ ] **Pay the Steam Direct Fee:**
  - [ ] Pay **\$100.00 USD** per AppID via business payment method *(recouped once the game passes \$1,000.00 USD in Adjusted Gross Revenue)*.
- [ ] **Claim Production AppID:**
  - [ ] Record the assigned Steam AppID in `[[03_Technical_Architecture]]` and configure depots/builds.

---

## 4. Steam Capsule & Graphical Asset Dimensions Checklist

All store page and library capsules must follow Valve's current high-resolution specifications. **Rule of thumb:** Keep key logos centered inside safe zones, avoid embedding review scores or discount badges, and ensure the gravitational/black-hole hook reads clearly at thumbnail scale (`[[01_Pitch_and_Scope]]`).

### 4.1 Storefront Capsules (Required for "Coming Soon" Page)
| Asset Name | Dimensions (`W × H` px) | Aspect Ratio | Format | Status |
| :--- | :--- | :--- | :--- | :--- |
| **Header Capsule** | `920 × 430 px` | ~2.14:1 | PNG / JPG | - [ ] Pending |
| **Small Capsule** | `462 × 174 px` | ~2.65:1 | PNG / JPG | - [ ] Pending |
| **Main Capsule** | `1232 × 706 px` | ~1.75:1 | PNG / JPG | - [ ] Pending |
| **Vertical Capsule** | `748 × 896 px` | ~5:6 | PNG / JPG | - [ ] Pending |
| **Page Background** *(Optional)* | `1438 × 810 px` | 16:9 | PNG / JPG | - [ ] Pending |

### 4.2 Steam Library Assets (Required for Build & Library View)
| Asset Name | Dimensions (`W × H` px) | Notes | Status |
| :--- | :--- | :--- | :--- |
| **Library Capsule** | `600 × 900 px` | Vertical box-art style; includes title logo. | - [ ] Pending |
| **Library Header** | `920 × 430 px` | Can match Store Header Capsule. | - [ ] Pending |
| **Library Hero** | `3840 × 1240 px` | Pure artwork banner **without** title text/logo; keep focal singularity near center safe zone. | - [ ] Pending |
| **Library Logo** | `1280 × 720 px` | Transparent PNG containing **only** the game title logo. | - [ ] Pending |

### 4.3 Icons, Screenshots, & Trailers
- [ ] **Community Icon:** `184 × 184 px` (JPG/PNG)
- [ ] **Client Icon:** `32 × 32 px` / multi-resolution `.ico` file (Windows executable & Steam client list icon)
- [ ] **Minimum 5 Store Screenshots:** `1920 × 1080 px` (16:9) showcasing:
  1. Microscopic Ecosystem gravitational feeding (`[[02_Game_Design_Brief]]`)
  2. Mid-scale transition & Action RPG build/skill UI
  3. Planetary/Stellar scale destruction
  4. Galactic Endgame consumption
  5. Competitive Multiplayer PvP growth race
- [ ] **Gameplay Trailer:** `1920 × 1080 px` @ `60 FPS` (`.mp4` H.264), hooks the viewer with gravitational pull + scale escalation within the first 5 seconds.

---

## 5. Commercial & Release Milestones

- **Target Launch Price (USD):** **\$12.99 – \$14.99 USD** (impulse-friendly indie Action Roguelite / Arena ARPG sweet spot).
- **Launch Discount:** **15% Launch Week Discount** (bringing launch-week price just above \$10.00 USD to maximize conversion and multiplayer friend-group adoption).
- **Release Model:** **Free Public Demo (Tiers 1–2 + 1v1/AI Skirmish) $\rightarrow$ Steam Next Fest $\rightarrow$ Full 1.0 Launch** (preserving the full 5-tier *Microscopic-to-Galactic* payoff for 1.0 launch).
- **Steam Next Fest Target Window:** **October 2027 / February 2028 Edition** (following Milestone 1 & 2 completion).
- **Target Launch Window:** **Q4 2027 / Q1 2028**

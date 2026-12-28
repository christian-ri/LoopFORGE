# LoopFORGE — Engineering Physics Rulebook

**Version:** 0.1 · 2026-12-17  
**Status:** proposed engineering specification, not a certified calculation method  
**Repository baseline:** LoopFORGE 0.15.0-preview.1, commit 96f36d0  
**Suggested repository path:** docs/engineering/physics-rulebook.md  
**Audience:** engineering developers, reviewers and Codex  
**Scope:** water-based building heating, building design heat loads, floor heating, other radiant surfaces, radiators, hydraulic networks, plant interfaces, design optimization and verification.

## 0. Authority and implementation contract

The objective is a single, traceable physics contract across standalone, CLI, Revit, optimization, calculation reports and commissioning comparisons. It supplements rather than silently replaces the existing engineering mathematics, requirements, verification plan and standards register.

This is a specification of the laws and model families required for the planned product, not an assertion that all are implemented or independently verified. It is not construction approval, a complete normative method, a manufacturer catalogue or a substitute for professional engineering review. Exact jurisdiction-specific factors, limits, test procedures and product coefficients must come from authorized reviewed sources. The public standards metadata cited below does not provide the full licensed procedures. In particular, do not implement normative factors or limit tables from guessed values. This rulebook must be reviewed by a qualified engineer before it is treated as an approved project-specific calculation contract. Formula and correlation families here are deliberately differentiated from normative method details.

Each rule has a permanent identifier. Classify each implementation as:

- **LAW:** conservation law, definition or mathematical consequence.
- **MODEL:** engineering idealization with explicit assumptions and validity range.
- **DATA:** empirical characteristic or supplied property with provenance and permitted interpolation.
- **PROFILE:** edition-specific standard, legal, contractual, product or project requirement; never imply universal applicability.
- **NUM:** numerical policy, not physical law.

Priority P0 = core heating design; P1 = expanded building/network scope; P2 = optional extension requiring a separate validation gate. The labels describe target implementation order, not completion.

### PHY-001 — Source of truth (P0)

For every rule implementation record: rule ID; equation revision; units and sign convention; input schema; required vs optional data; validity predicate; source (including version, rights and product where applicable); algorithm and tolerances; diagnostics; test IDs; implementation status; independent validation status.

One physics implementation per rule in the portable core; all application entry points call it. Do not duplicate formulas in ViewModels, Revit adapters, report generators or optimization code. Keep design inputs, assumptions, manufacturer records, solved states and measured states separate. Store each result with the exact input revision and method versions. Invalidate dependent results when an input changes.

### PHY-002 — Result and failure semantics (P0)

Separate:
- design requirement (desired target);
- available capacity at a specified operating condition;
- predicted actual delivered power from the solved operating point;
- credited power against an allocation target;
- measured power;
- verification level (estimated, supplied characteristic, independently qualified, normative profile verified);
- computation status (not run, current, stale, incomplete, out of range, infeasible, non-converged, computed).

A positive capacity does not prove that the pump can deliver the necessary flow. A successful numerical solve is not an engineering or regulatory approval. Never silently clamp, substitute or extrapolate unknown physical facts. Zero, unknown, not applicable and invalid are distinct. A failed candidate is not evidence that every candidate is infeasible.

### PHY-003 — Internal units and symbols (P0)

Use SI internally; create explicit typed quantities or validated DTOs. Display units only at application boundaries. Use absolute temperatures in kelvin for radiation, thermodynamic state and property functions; differences in K equal differences in °C.

| Symbol | Definition | SI unit |
|---|---|---|
| T, ΔT | absolute temperature, temperature difference | K, K |
| Φ | thermal power, positive in the explicitly defined direction | W |
| q'' | surface heat flux | W/m² |
| Q_v | volumetric flow, signed in graph orientation | m³/s |
| ṁ | mass flow | kg/s |
| ρ, μ, c_p, k_f | fluid density, dynamic viscosity, isobaric heat capacity, conductivity | kg/m³, Pa·s, J/(kg·K), W/(m·K) |
| h | specific enthalpy | J/kg |
| A, V, L, D_i, D_o, s, ε | area, volume, length, inner/outer diameter, pitch, absolute pipe roughness | m², m³, m |
| λ | material thermal conductivity | W/(m·K) |
| R_A | area-specific thermal resistance | m²·K/W |
| R_th | lumped thermal resistance | K/W |
| U, G | transmittance and lumped conductance | W/(m²·K), W/K |
| ψ, χ | linear and point thermal bridge coefficients | W/(m·K), W/K |
| p, Δp | pressure and pressure difference | Pa |
| f_D, ζ, Re, Pr, Nu | Darcy friction factor, local loss coefficient, Reynolds, Prandtl, Nusselt | dimensionless |
| H, z, g | pump head, elevation, standard gravity | m, m, m/s² |
| K_v | valve flow coefficient under its reference convention | m³/h at 1 bar reference differential |
| n_air | air change rate | 1/h |
| n_c | empirical characteristic exponent | dimensionless |

Conversions: T[K] = T[°C] + 273.15; 1 mm = 0.001 m; 1 L/h = 1/(3.6×10⁶) m³/s; 1 m³/h = 1/3600 m³/s; 1 kPa = 1000 Pa; 1 bar = 100000 Pa; 1 kW = 1000 W; 1 kWh = 3.6 MJ. Absolute pressure is gauge pressure plus atmospheric pressure. Do not mix the two.

### PHY-004 — Physical domain (P0)

Default domain: steady, single-phase, fully filled, liquid hydronic networks; low Mach number; forward heating for passive heating surfaces, no boiling/freezing or two-phase flow. Constant-property calculations are a declared simplification. Temperature-dependent fluid models, natural circulation, dynamic controls, cooling and safety sizing have their own applicability predicates. A product's allowable pressure, temperature and flow envelope takes precedence over computational bounds; never infer allowable operating limits from a solver's convergence.

## 1. Geometry and areas

### GEO-001 — Geometry measures (LAW, P0)

For planar polygon vertices (x_i,y_i), use the signed shoelace sum and winding-aware holes:

$$A=\frac12\left|\sum_i(x_i y_{i+1}-x_{i+1}y_i)\right|.$$

For a constant-height prism, V = A h_room. For general volumes integrate cross-sectional area over elevation or use a watertight solid; never substitute bounding-box volume. A planar wall has gross area Lh only if rectangular. Net opaque area equals gross area minus the union of hosted openings. Use actual surfaces for sloping or segmented walls. Check positive dimensions, valid holes, non-overlap, closed boundaries and consistent coordinate transforms.

### GEO-002 — Shared thermal surfaces (LAW/MODEL, P0)

Partition envelope faces into mutually exclusive outdoor, ground, unheated-space and heated-neighbour boundaries. Split at partial adjacency. Every paired interior face has opposite orientations, identical exchanged area and the same conductance. Store stable IDs and distinguish heat-load reference dimensions (profile-defined) from clear physical routing dimensions. A thermal face must not be assigned twice or omit openings.

### GEO-003 — Active heated area (LAW/MODEL, P0)

A_active = measure(A_clear ∩ A_permitted − union(A_excluded)). Keep explicit transit, movement-joint, perimeter and unheated/blocked regions. Partition into disjoint thermal zones, each with a matching construction and characteristic. The routed active area, not the total room area, drives emitter output. Report unrouted planned area separately. Do not count lead areas twice. Credit lead heat to the zone where it is physically delivered when modelled.

### GEO-004 — Pipe centerline length (LAW, P0)

$$L=\sum_{\text{straight}} \|\mathbf{x}_{i+1}-\mathbf{x}_i\|+\sum_{\text{arc}}r_j|\theta_j|.$$

Angles in radians; include supply and return leads and vertical transitions in the hydraulic length. Geometry is authoritative. Record coiled length, lead length and total length separately. Tessellations must have a declared geometric error bound; pressure loss must use analytic or measured centerline length, not an unqualified displayed approximation.

A preliminary straight-lane estimate is L_coil ≈ A_active/s; it omits end turns, clearance, leads and obstacles. Never use as accepted circuit length. For unobstructed rectangular serpentine routing with already inset centerline spans W (longitudinal) and H (transverse), pitch s, N = floor(H/s)+1, U-turn radius r=s/2, L_coil = N(W−s)+(N−1)πr, provided N≥2, W>s and turns fit. A single straight lane has no U-turn length. Actual generated geometry wins.

### GEO-005 — Physical fit (PROFILE/DATA/MODEL, P0)

For non-adjacent pipe centrelines require swept clearance: distance ≥ (D_o,1+D_o,2)/2 + required gap. Centreline-to-obstacle distance ≥ D_o/2 + required clearance. At bends curvature magnitude κ ≤ 1/r_min; qualified minimum centerline bend radius comes from the chosen pipe and installation method. Verify pitch normal to adjacent runs, no unapproved crossings, movement joints, continuous paths, two distinct leads, unique port allocation, adequate corridor width, product/installation limits and actual connector access. Reject geometrically infeasible routes even if calculations meet thermal targets.

### GEO-006 — Laying pattern (MODEL/DATA, P1)

Meander, double meander, bifilar spiral, perimeter and hybrid layouts are explicit generated paths with actual direction, spacing, turns and materials. The pattern influences length, loss coefficients, thermal field and spatial uniformity. Do not invent a pattern efficiency multiplier. Use pattern-specific qualified performance data if required; otherwise verify a distributed thermal model. A uniform average curve does not establish uniform surface temperatures.

## 2. Building design heating load

### LOAD-001 — Thermal conductivity and resistance (LAW/MODEL, P0)

Fourier conduction: heat-flux vector = −λ∇T for homogeneous isotropic material.

For one-dimensional homogeneous layers in series:
$$R_{A,i}=d_i/\lambda_i,\qquad
R_{A,total}=R_{si}+\sum_i R_{A,i}+R_{se},\qquad U=1/R_{A,total}.$$

Require positive finite thickness/conductivity or a defined resistance, and valid boundary resistances for heat-flow direction. Air layers, framing, thermal fasteners and heterogeneous or metal-bridged constructions require reviewed assembly procedures or measured U-values. Simple area-weighted parallel conductances apply only to independent parallel paths between equal boundary temperatures; not a universal heterogeneous-wall calculation. Keep design material values and product declarations separate. Source: [S04], [S09].

### LOAD-002 — Transmission across a face (LAW/MODEL, P0)

$$G_i=U_i A_i,\qquad \Phi_{i\to j}=G_i(T_i-T_j).$$

Use net opaque area and separate window/door U-values including appropriate assemblies and dimensions. Signed losses to neighbours may be negative. Internal transfers must cancel when aggregating the complete conditioned system. Use a climate/profile-derived external design temperature rather than arbitrary annual averages. Radiant boundary temperatures are model-specific.

### LOAD-003 — Thermal bridges (MODEL/DATA, P0)

$$G_{TB}=\sum_k\psi_k L_k+\sum_l\chi_l,\qquad
\Phi_{TB}=\sum_b G_{TB,b}(T_i-T_b).$$

Assign each bridge to the relevant thermal boundary; avoid double counting embedded in U-values, corners or overlapping bridge allowances. ψ derives from the difference between the detailed two-dimensional conductance per length and reference one-dimensional contributions (consistent geometry); χ is the analogous three-dimensional point contribution. Signed corrections are possible for consistent reference conventions. A nonnegative aggregate bridge allowance is only a simplified input mode. Use authorized values or qualified simulation; no invented default. [S06]

### LOAD-004 — Ground contact (MODEL/PROFILE, P0)

A user-supplied effective boundary temperature and resistance permits screening:
$$\Phi_g=G_g(T_i-T_{g,eff}),\qquad G_g=A_g/R_{A,eff}.$$

Do not advertise this as ISO 13370 or DIN EN 12831. A normative ground model must obtain the applicable ground conductances, periodic temperature term, geometric perimeter/area relation, soil conductivity, basement depth, insulation and climatic factors from the licensed method; implement distinct configurations and validation cases. Soil-facing walls and outdoor-facing portions must be separated. Characteristic floor dimension where applicable: B' = 2A/P for the reference area and exposed perimeter defined by the method, P>0. Do not reuse the envelope ground R as heater-plane-to-ground R. [S05]

### LOAD-005 — Unheated zones and adjacent rooms (LAW/MODEL, P0/P1)

For a known buffer temperature use LOAD-002. For an unknown steady unheated zone b with no storage:
$$\sum_jG_{bj}(T_j-T_b)+\Phi_{gain,b}=0,\qquad
T_b=\frac{\sum_jG_{bj}T_j+\Phi_{gain,b}}{\sum_jG_{bj}}.$$
Include linear sensible ventilation paths in G only when their physical boundary and flow are defined. Multiple coupled unknown zones require a linear/nonlinear system. A generic correction b_T=(T_i−T_b)/(T_i−T_e) is only defined when T_i≠T_e and must follow the chosen method. Do not assume every attic/basement equals outdoors or soil.

### LOAD-006 — Sensible ventilation (LAW/MODEL, P0)

$$\dot V_{air}=n_{air}V/3600,\qquad \Phi_V=\rho_{air}c_{p,air}\dot V_{air}(T_i-T_{in}).$$

Use separate exhaust, supply, infiltration and interzone streams with conservation; do not sum overlapping airflow assumptions. For fixed properties and balanced sensible heat recovery with equal heat-capacity rates:
$$\Phi_V=\rho_{air}c_{p,air}[\dot V_{unrec}(T_i-T_e)+\dot V_{rec}(1-\eta_s)(T_i-T_e)].$$

0≤η_s≤1; frost/bypass or unequal streams require actual recovery model. The familiar approximate 0.34 Wh/(m³·K) is volumetric air heat capacity divided by 3600, not a universal constant. Use validated air properties and the applicable airflow sizing method. No automatic normative infiltration assumption.

### LOAD-007 — Pressure-driven infiltration (MODEL/PROFILE, P1)

For calibrated leakage path: Q_v=C sign(Δp)|Δp|^n, C in m³/(s·Pa^n), with test-derived exponent and pressure range. Wind contribution Δp_w=½ρ_air v_w²(C_p,a−C_p,b); stack contribution from hydrostatic differences. Solve mass balance of indoor airflow network; apply outdoor, interzone and recovery temperatures in LOAD-006. Blower door n50 gives Q_50=n50 V/3600, not operational ACH; conversion or profile method must be independently qualified.

### LOAD-008 — Zone design requirement and signed balance (LAW/MODEL/PROFILE, P0)

$$\Phi_{loss,i}=\sum_j\Phi_{i\to j}+\Phi_{V,i}+\Phi_{TB,i},\qquad
\Phi_{design,i}=\max(0,\Phi_{loss,i}+\Phi_{pickup,i}-\Phi_{gains,allowed,i}).$$

This is a general accounting identity, not a normative load formula. The profile decides which gains, ventilation, external and adjacent boundary temperatures and reheating allowances apply. Heating-up allowance must be independently derived/supplied or omitted explicitly, not guessed. Keep signed loss components before clamping. In steady-state building boundary balance cancel all internal transfers (including upper/lower slab transfers) and sum external losses before clamping. Sum room design targets separately: this can differ from coincident building plant requirement. Document external room load overrides; never overwrite computed load components with overrides.

### LOAD-009 — Dynamic zone and building storage (LAW/MODEL, P2)

$$C_i\,dT_i/dt=\Phi_{emit,i}+\Phi_{solar,i}+\Phi_{internal,i}-\sum_jG_{ij}(T_i-T_j)-\Phi_{V,i}.$$

Here C_i [J/K] is effective thermal capacity; one-node approximations require validation for thermal mass, controls and gains. Explicit multidimensional assemblies have spatial storage. Reheat screening Φ_pickup≈C_eff ΔT/t_recovery is only a simplified mean storage term, not a normative allowance (concurrent losses and controls matter). Design-day steady heating loads must not be confused with annual energy or dynamic peak calculations.

## 3. Fluids and energy transport

### FLU-001 — Fluid properties (DATA, P0)

Use qualified functions ρ(T,p,x), c_p(T,p,x), μ(T,p,x), k_f(T,p,x), h(T,p,x); x denotes mixture concentration with explicit mass or volume basis and formulation. Water: IAPWS thermodynamic/viscosity references [S07]. Glycol: authorized fluid-specific tables (not water extrapolation). Require tabulated bounds, liquid phase and product limits. Validate interpolation, unit conversions, consistency of enthalpy and heat capacity; no extrapolation without a qualified method. Piecewise linear c_p(T) can be integrated exactly interval by interval at constant pressure and concentration. Report where mean-state properties approximate local values.

### FLU-002 — Mass and volume (LAW, P0)

$$\dot m=\rho\dot V,\qquad A_p=\pi D_i^2/4,\qquad v=\dot V/A_p.$$

Compute supply and return volume flows with their respective densities, while mass flow is conserved. Constant density permits volume continuity. A volume-flow meter reading must specify reference measurement temperature/state.

### THM-001 — Fluid energy balance (LAW, P0)

$$\Phi_{water}=\dot m(h_{in}-h_{out}).$$

At constant p and composition with negligible kinetic/potential-energy change, h_in−h_out = ∫ from T_out to T_in of c_p(T,p,x)dT. For constant c_p, Φ_water = ṁ c_p(T_in−T_out) = ρQ_v c_p ΔT. Define sign positive for fluid heat rejection. Reverse flow swaps inlet/outlet. Zero flow cannot transport positive steady power. Pump mechanical energy, dissipation and pressure-dependent enthalpy are either explicitly included in the complete balance at their defined boundary or declared negligible for the reduced thermal model. Do not double count pump energy as heat.

### THM-002 — Design flow is a target, not a solution (LAW, P0)

$$\dot m_{target}=\frac{\Phi_{water,target}}{h(T_V)-h(T_R)},\qquad
Q_{v,target}=\dot m_{target}/\rho(T_V).$$

Require positive spread and power for forward heating; zero spread with positive power is infeasible. A floor's total water-side duty includes useful heat and downward/lead losses. A target flow must be reconciled with actual pressure boundaries and available emitter capacity.

### THM-003 — Temperature inversion (LAW, P0)

For a solved flow and known exchanged power, h_out=h_in−Φ_water/ṁ. Invert h(T,p,x) within valid phase and range. At constant c_p, T_out=T_in−Φ_water/(ṁc_p). A passive device cannot force temperature beyond physical receiver limits; if prescribed heat would violate those limits, solve the coupled emission instead. No forced temperature for an isolated zero-flow branch.

### THM-004 — Junction mixing (LAW, P0)

$$\sum_{in}\dot m=\sum_{out}\dot m,\qquad
h_{mix}=\frac{\sum_{in}\dot m_jh_j}{\sum_{in}\dot m_j}.$$

For a well-mixed adiabatic node with same fluid and constant c_p, T_mix = Σ(ṁ_j T_j)/Σṁ_j. Include heat/work added directly to a node when present. Mix by enthalpy, not unweighted temperatures and not arbitrary reference directions. No mixing across hydraulically separated domains. Zero-inflow node temperature is undefined absent another boundary.

### THM-005 — Distribution pipe heat loss (LAW/MODEL, P1)

Resistances per unit pipe length (K·m/W): R'_conv,i=1/(h_i2πr_i); R'_wall=ln(r_o/r_i)/(2πλ_pipe); R'_ins=ln(r_ins/r_o)/(2πλ_ins); R'_conv,o=1/(h_o2πr_ins). Sum valid concentric layers and boundary terms, including contact/other paths if qualified. U'=1/ΣR' [W/(m·K)], UA=U'L [W/K]. For fixed ambient T_a, constant properties and uniform U':
$$T_{out}=T_a+(T_{in}-T_a)\exp[-U'L/(\dot m c_p)],\quad
\Phi_{pipe}=\dot m c_p(T_{in}-T_{out}).$$
Use segments for varying ambient, insulation, fluid state and exposure. Embedded/sister pipes need a coupled heat-transfer model rather than independent cylindrical losses. Credit heat only to the receiving room/boundary; transit loss is not necessarily lost to outdoors. At zero flow this steady transport formula is invalid.

## 4. Underfloor and radiant heating

### UFH-001 — Logarithmic mean medium excess temperature (MODEL, P0)

For a uniform forward heating surface with stable room temperature T_i and T_V>T_R≥T_i:
$$a=T_V-T_i,\quad b=T_R-T_i,\quad
\Delta T_{lm}=\frac{a-b}{\ln(a/b)}.$$
Use limit ΔT_lm=a for a=b>0; b→0⁺ gives zero; both zero gives zero. Near equal values use numerically stable log1p or a validated series. A passive uniform-heating characteristic whose declared domain does not include zero must reject it even if the mathematical limit exists. Negative/crossed terminal excesses require a dedicated signed spatial model; never take absolute values. Equal supply/return with positive duty requires unbounded flow in the steady reduced model.

### UFH-002 — Qualified characteristic (DATA/MODEL, P0)

$$q''_{up}=q''_{ref}\left(\frac{\Delta T_{lm}}{\Delta T_{ref}}\right)^{n_c},\quad
\Phi_{up}=A_{active}q''_{up}.$$

This is a general fitted characteristic family, not a replacement for the complete EN 1264 or ISO 11855 calculation procedure. A linear law q''=K_H ΔT_lm is the special case n_c=1. K_H [W/(m²·K)] is system-dependent, not a universal constant. Store source, system/revision, declared medium-excess convention, q_ref, ΔT_ref, exponent, range, active-area convention, fluid and minimum flow/regime assumptions, permitted pipe sizes, wall thickness/material, pitch, screed type/conductivity/depth, insulation, covering resistance, layout and test conditions. If a valid measured table is available, use reviewed interpolation within its qualified axes instead of inventing coefficients. [S02], [S03], [S08]

No curve is selected for a different construction, pitch, pipe size or cover by arbitrary scaling. Multiple zones use actual individual A and T conditions. Record whether heat transfer coefficient inside the pipe is already implicit in the curve. Do not apply a second serial pipe resistance or correction already included in the characteristic.

### UFH-003 — Downward and lateral heat (MODEL/DATA, P0)

For the reduced two-path model (an approximation of a distributed multi-receiver circuit), with effective resistance explicitly defined from mean water to lower receiving boundary T_b (or a validated equivalent coefficient):
$$\Phi_{down}=A_{active}\frac{\Delta T_{lm,b}}{R_{A,water\to b}}.$$
Compute ΔT_lm,b using UFH-001 with T_b, only in its forward domain. If source defines resistance from **pipe plane** instead, solve for actual pipe-plane temperature using separate water-to-plane resistance or qualified effective model; do not equate pipe-plane and water temperatures without explicit screening assumption. Existing LoopFORGE's lumped model uses a pipe-plane resistance with medium temperature as a simplification; correct or qualify before engineering acceptance. The lower shell U-value used in LOAD is not automatically this resistance. Heat exiting to a heated lower room is a signed incoming gain there, not a building loss; prevent double counting in plant duty and room balances. Lateral paths need explicit boundaries or declared neglect.

### UFH-004 — Coupled circuit balance (LAW/MODEL, P0)

$$\dot m[h(T_V)-h(T_R)]=
\Phi_{up}+\Phi_{down}+\Phi_{lateral}+\Phi_{lead}.$$

All quantities evaluated consistently at the same operating point and actual fluid state. For unheated insulated leads omit a term only if declared, not automatically zero for all designs. If leads lose heat, evaluate the panel inlet and outlet distinct from manifold supply/return. For each circuit combine UFH-002/003, THM-001 and HYD-002 through HYD-005. Useful output to the intended room, total water duty and heat delivered elsewhere must remain distinct.

### UFH-005 — Operating modes and degrees of freedom (NUM/MODEL, P0)

| Inputs fixed | Unknowns solved | Constraint |
|---|---|---|
| Supply + return | flow, useful output, duty, pressure drop | positive spread, valid curve and temperatures |
| Supply + mass or inlet volume flow | return + heat quantities, drop | solve energy residual, not set return independently |
| Supply + target useful power | return + flow and drop | solve target and energy balance; impossible targets reject |
| Supply + available differential pressure | flow + return + powers | solve energy and complete branch pressure law |
| Supply + network and control settings | all branch flows and temperatures | simultaneous mass, pressure, energy and controller constraints |
| Optimized design | selected free parameters + state | locks, bounds, admissible geometry/products |

Keep supply fixed only where the actual source/mixing boundary sets it; supply can itself be an unknown in a coupled network. Do not treat flow, both temperatures, output and pressure drop as independently editable physical facts. If too many quantities are fixed, check consistency or reject. If underspecified, request a boundary. Use safeguarded root-finding within valid intervals, check residuals in physical units, allow nonmonotone/active branch cases to use a general solver; no root or ambiguous roots must be reported. Do not assume all variable-property or regulated-valve pressure residuals are monotone.

### UFH-006 — Surface convection and radiation (LAW/MODEL, P0/P1)

Local surface heat flux toward the room:
$$q''_{conv}=h_c(T_s-T_{air}),\qquad
q''_{rad}=\epsilon_s\sigma(T_s^4-T_{rad,eff}^4),\quad
q''_{room}=q''_{conv}+q''_{rad}.$$

σ≈5.670374419×10⁻⁸ W/(m²·K⁴) [S18], absolute K; ε_s dimensionless emissivity in 0..1. Effective radiant temperature convention assumes an appropriate enclosure/surface-exchange model; general interacting surfaces require radiosity/view factors with reciprocity and closure. Convective coefficient depends on orientation, surface temperature and flow regime; it is not universal. A linearized surface law q''≈h_total(T_s−T_ref) is permitted only with qualified h_total and reference convention. Inverse average screening T_s≈T_ref+q''/h_total does not establish maximum local temperature. Apply profile/product surface limits using the correct average/local definition. No hardcoded universal 29 °C limit across all uses.

### UFH-007 — Distributed heat transfer and slab field (LAW/MODEL, P1)

For each solid region solve the stationary heat equation ∇·(λ∇T)+q'''=0, or transient ρ_s c_s ∂T/∂t=∇·(λ∇T)+q'''. Units q''' [W/m³]. Prescribe pipe-wall coupling, conductive interfaces (temperature/flux continuity unless a contact resistance is defined), convective/radiative and lower/side boundary conditions. Mesh refinement around pipes and geometry must be verified.

For a pipe coordinate ℓ, with positive flow in its physical direction:
$$\dot m\,dh_w/d\ell=-q'_w(\ell),\qquad q'_w=G'_w(T_w-T_{solid,interface}).$$

Here G' [W/(m·K)] includes exactly the identified water-to-interface pathways. A control-volume discretization uses G_ij=λ A_face/d for homogeneous adjacent cells, or the reciprocal of the two half-cell/contact resistances. At steady state each cell satisfies ΣG_ij(T_j−T_i)+Φ_source,i=0 plus boundary fluxes. Integrate actual useful room flux and lower losses over surfaces. Use surface temperature minimum, maximum, distribution and grid-convergence evidence; report energy closure. For simplified sheet models explicitly delimit their inability to resolve depth/local peaks. Do not add a separate empirical full floor output curve onto a field model of the same heat path.

### UFH-008 — Pipe internal convection (MODEL/DATA, P1)

$$Re=\rho|v|D_i/\mu,\qquad Pr=c_p\mu/k_f,\quad h_i=Nu\,k_f/D_i.$$
For fully developed laminar Newtonian flow in a straight circular tube with constant wall temperature, Nu=3.66; with constant wall heat flux, Nu=4.36 (ideal boundary cases; [S19]). Thermal entry effects, curvature, mixed convection and turbulent correlations require reviewed applicability and properties; select and validate a source-specific correlation rather than use one constant across regimes. Do not apply these ideal values outside their assumptions or when product characteristic already incorporates internal convection.

### UFH-009 — Capacity, coverage and allocation (LAW/MODEL, P0)

For positive room target P_target, capacity ratio = Φ_available/P_target; predicted delivered ratio = Φ_actual/P_target; desired ratio r_target defines Φ_goal=r_target·P_target. Deficit=max(0,Φ_goal−Φ_actual), surplus=max(0,Φ_actual−Φ_goal) only for a valid solved state. If target is zero, ratio is undefined and display not applicable; do not automatically heat a zero-load room unless the user deliberately specifies a positive target. Design allocation: floor_target = f_floor Φ_goal, radiator_target = (1−f_floor)Φ_goal, 0≤f_floor≤1. Credit and transfer of reserve between emitters are explicit policies. Keep physical sum of actual outputs separate from capped allocation credit and available capacity; actual oversupply may not be hidden. A modelled downward contribution from a circuit in another room is included exactly once in the recipient's heat balance. Treat explicit under/overcoverage as a target, not permission to override hard limits.

### UFH-010 — Constraint order (PROFILE/DATA, P0)

Check geometry, hydraulic pressure and flow, product temperature/pressure, floor finish, assembly, maximum local/mean surface temperature where applicable, comfort/zone rules and actual coverage. A room with 100% calculated nominal capacity but unrouted area, missing characteristic, unverified local surface peak or unavailable hydraulic operating point remains a review case. No unsupported positive compliance verdict.

### UFH-019 — Local floor systems and mean-temperature screening (MODEL/DATA, P1)

Use UFH-002 with the exact selected assembly, tube, finish and pitch. For straight heating lines apply the measured slope to logarithmic water excess. Enforce both tabulated maximum excess and output. Apply a perimeter limit only on explicitly designated perimeter geometry. Respect actual installation limits and reserve the lead pair under GEO-005.

For a uniform, heated floor the published [Uponor basic curve](https://www.uponor.com/de-de/unternehmen/presse/fachbeitraege/fa-uponor-klett-auslegung) permits a screening mean. Invert the positive upward room flux as $T_m=T_i+(q''/8.92)^{1/1.1}$ with flux in W/m², differences in K and coefficient in W/(m² K^1.1). Reject a result above supply or the room screening limit. This replaces the separate UFH-006 inversion for this estimate only. It adds no heat. It cannot verify peaks or serve as the boundary of a resolved slab simulation.

Use the explicit water-referenced UFH-003 boundary or a confirmed ground-only series resistance estimate under the [documented assumptions and source limits](../ufh-catalog.md). Invalidate changed assumptions. Require independent input review before use outside preliminary studies.

## 5. Hydraulics of pipes, fittings, valves and networks

### HYD-001 — Pressure datum and energy head (LAW/MODEL, P0)

For constant density and velocity effects represented in component losses, piezometric pressure at node i is Π_i=p_i+ρgz_i; g=9.80665 m/s² (standard gravity). General mechanical head includes v²/(2g). For steady incompressible flow with representative mean velocities, extended Bernoulli between stations 1 and 2 is:
$$\frac{p_1}{\rho g}+z_1+\frac{\alpha_1v_1^2}{2g}+H_{pump}-H_{loss}=\frac{p_2}{\rho g}+z_2+\frac{\alpha_2v_2^2}{2g}.$$
Here α is the kinetic-energy correction appropriate to the velocity profile (often approximated as 1 in turbulent flow). [S17] Use junction definitions and loss models consistently. Elevation changes local static pressure; in a closed constant-density circulation loop net elevation cancels. Do not add building height as continuous pump head. For variable-density circuits, hydrostatic terms must integrate ρg dz along each path; natural circulation is a separately qualified extension.

### HYD-002 — Velocity and flow regime (LAW, P0)

$$v=4Q_v/(\pi D_i^2),\quad Re=\rho|v|D_i/\mu.$$
Use inner diameter; positive fluid viscosity and density. At zero flow v=Re=0; friction factor need not be returned. Keep velocity and Reynolds as diagnostic outputs, compare against supplied/profile-specific limits, not invented universal maxima.

### HYD-003 — Darcy–Weisbach pipe law (LAW/MODEL, P0)

Signed oriented drop:
$$d_e(Q_v)=\left(f_D L/D_i+\sum_j\zeta_j\right)\frac{\rho v|v|}{2}.$$

For local losses with another reference cross-section, use its local velocity and correctly mapped coefficient individually. Report friction, local and complete differential-pressure terms separately. At Q_v=0 use continuous zero-drop limit. Circular full pipe, Newtonian liquid; use segment-specific D, properties and roughness. For constant D, fully developed laminar flow without local terms:
$$d_{lam}=128\mu LQ_v/(\pi D_i^4).$$
Do not confuse Darcy and Fanning friction factors. Pressure gradient = |d_friction|/L for straight-pipe friction; total per-length gradient labeled separately. L=0 makes gradient undefined. [S10]

### HYD-004 — Darcy friction factor (MODEL, P0)

Laminar f_D=64/Re. Turbulent fully developed circular pipe, Colebrook relation:
$$1/\sqrt{f_D}=-2\log_{10}\left(\epsilon/(3.7D_i)+2.51/(Re\sqrt{f_D})\right).$$

Use absolute roughness ε and check ratio. Existing solver uses Re≤2000 laminar, Re≥4000 turbulent, and smooth transition blending in between. This regime interpolation is a numerical engineering choice (not an exact physical law); retain for compatibility only with qualified range and tests. At transition t=(Re−2000)/2000, w=t²(3−2t), f=(1−w)f_lam+w f_turb. No unsupported extrapolation; document solver limits and comparison to independent data. In curved circuits, appropriate qualified corrections or local coefficients may be needed. [S10]

### HYD-005 — Fittings, bends and equipment pressure loss (DATA/MODEL, P0)

For fittings Δp=ζρv²/2; ζ depends on geometry, flow direction, regime and reference area. Equivalent length L_eq=ζD_i/f_D when same velocity/f convention and applicable; use either equivalent length or ζ, never both. Manufacturer component characteristic Δp=F(Q_v,T,x,setting,direction) is preferred. A positive lumped quadratic loss R_Q Q_v|Q_v| [Pa] has R_Q units Pa·s²/m⁶ and is valid only for the declared range. Use curve/table if nonquadratic; do not invent resistance. Allow check-valve cracking pressure and asymmetric laws only with sourced data and correct active constraints. A shut valve constrains flow to zero; not an arbitrary giant finite resistance.

### HYD-006 — Valve flow coefficient (MODEL/DATA, P0)

With K_v in m³/h at 1 bar reference pressure for reference water density ρ_ref=1000 kg/m³:
$$|Q_v|=\frac{K_v}{3600}\sqrt{\frac{|\Delta p|}{10^5}\frac{\rho_{ref}}{\rho}},\quad
d=10^5(\rho/\rho_{ref})(3600/K_v)^2 Q_v|Q_v|.$$
Map actual preset/stroke to authorized K_v data. Inverse target K_v=(3600|Q_v|)√[(10⁵ρ/ρ_ref)/|Δp|]. Requires positive available drop and valid turbulent incompressible liquid sizing range without cavitation/viscosity corrections. Pressure-independent control valves require their minimum differential pressure, control band, maximum flow and failure behavior; never use simple fixed K_v throughout regulation range. [S11]

### HYD-007 — Valve authority and differential-pressure budget (MODEL, P1)

For a conventional modulating valve in a defined series controlled circuit, design authority a=Δp_valve,design/(Δp_valve,design+Δp_other,design) at the same design flow under a specified constant available differential pressure. Other arrangements require their own authority definition and control scenario. Do not confuse measured valve pressure fraction under arbitrary operation with design authority. Available valve pressure residual = available circuit differential − all other circuit losses at target flow. If ≤0 and positive target requires throttling, no suitable preset exists on that boundary. Select a supported preset and re-solve; report error and remaining pressure. Verify product/control requirements without universal authority threshold.

### HYD-008 — Network continuity and cycle law (LAW/MODEL, P0)

Let B be the directed vertex-edge incidence matrix (−1 tail, +1 head), m the signed edge mass-flow vector, s the net external injection at nodes (positive supply). Then:
$$B\dot{\mathbf m}+\mathbf s=0,\qquad
d_e(Q_{v,e},T_e,\dots)=\Pi_{from,e}-\Pi_{to,e}.$$

For a sealed constant-density domain BQ=0. A graph with n nodes, m edges and c connected components has m−n+c independent cycles. With cycle basis C, BC=0; Q=Cx for sealed constant density; loop residual Cᵀd(Cx)=0. For variable-density use mass flows and local volumetric flow in each component, pressure equations with correct hydrostatic terms; not constant-density volume-cycle continuity. One pressure datum per independent fluid domain, and compatible source/demand boundaries. Detect disconnected, isolated, dead-end, duplicated, misoriented and singular graphs. A closed branch without a return path has zero steady through-flow, not imaginary circulation. A flow boundary and pressure boundary must not overconstrain a degree of freedom. [S10]

### HYD-009 — Series, parallel and manifold losses (LAW/MODEL, P0)

Series components carry the same mass flow and sum oriented drops; parallel branches share the pressure difference between common nodes, not necessarily equal flow. At manifolds use continuity, common supply/return nodes and actual header segments, branch losses and valves. For purely quadratic same-density branches, R_series=ΣR_i and R_parallel=(Σ1/√R_i)⁻² (positive R, consistent flow sign). Do not apply this shortcut to general nonquadratic or controlled networks. A manifold pressure budget includes branch, supply/return header, valve and distribution losses.

### HYD-010 — Critical path and balancing (MODEL, P0/P1)

For each demanded design flow, path loss is sum of actual component losses at **shared-segment total flow**. For simple one-pump passive parallel systems, required source differential is maximum path demand including necessary regulating-device reserve at design operation; the remaining branches need a positive balancing/control budget. In arbitrary meshed/multi-pump/control networks solve all nodes and controls; no longest-pipe shortcut. Relative deviation e_i=(ṁ_i−ṁ_target,i)/ṁ_target,i for positive target; use an absolute criterion for zero target. Optimization minimizes stated flow deviations and other design objectives subject to constraints. A hydraulic state is accepted only with available product presets and re-solved flows; designed preset is not measured or commissioned.

## 6. Pumps, pressure and plant boundaries

### PLANT-001 — Pump performance (DATA/MODEL, P0)

For a supplied speed and fluid state, Δp_gain=ρg H(Q_v,N,fluid). In oriented pressure-drop law pump d=−Δp_gain. An illustrative quadratic Δp_gain=p_0−aQ_v² may be used only as a documented fit within its range and with a positive admissible flow/head. Select real curve and allowable range, not a reference pump tuned to desired branch flows. The operating point solves pump curve against the entire network. Reject reverse operation outside supported mode, unavailable head, excessive flow/temperature and invalid operating range.

### PLANT-002 — Speed affinity and electrical power (LAW/MODEL/DATA, P1)

For geometrically similar operation of the same pump and unchanged fluid with s_N=N/N_ref>0:
$$H(Q,N)=s_N^2 H_{ref}(Q/s_N),\quad
P_{hyd}=\Delta p_{gain}Q_v=\rho gHQ_v,\quad P_{el}=P_{hyd}/\eta_{total}.$$

At homologous points Q∝N, H∝N², hydraulic power∝N³. Actual efficiency map, speed/control bounds and manufacturer data govern; do not assume constant efficiency. η_total in (0,1] only for valid powered operating point. Nominal hydraulic power is not annual energy. Integrate operating electrical power over time E_el=∫P_el dt with realistic load/control scenarios. [S12]

### PLANT-003 — Mixing and temperature control (LAW/MODEL, P0/P1)

For adiabatic hot source plus return recirculation: ṁ_mix=ṁ_hot+ṁ_rec; h_mix=(ṁ_hot h_hot+ṁ_rec h_ret)/ṁ_mix; hot mass fraction x=(h_mix−h_ret)/(h_hot−h_ret), if denominator nonzero. 0≤x≤1. Solve flows with physical valve characteristics, available pressure and controller bounds; mixing temperature beyond inlet extrema is infeasible absent an external heat source. One-pipe bypass uses the same mass/enthalpy balance after separating emitter and bypass branches. A downstream emitter receives actual mixed inlet temperature, not original source supply.

### PLANT-004 — Source capacity and water temperature (LAW/DATA, P0)

Source delivered water-side heat Φ_source=ṁ(h_supply−h_return). Simultaneously satisfy load duty, generator curve/capacity, temperature lift, fluid compatibility, flow range, source pressure loss and control. With insufficient capacity solve supported actual state or mark unmet demand, never assume nominal supply remains available. For heat pumps COP_heat=Φ_hot/P_el; source extraction Φ_cold≈Φ_hot−P_el when all energy boundaries match. Use qualified COP/capacity maps versus source/sink temperatures, part load, defrost and auxiliary power. For fuel source η=Φ_useful/P_fuel with stated LHV/HHV basis; never mix bases. Annual performance requires time/load model. No fabricated performance data.

### PLANT-005 — Heat exchanger (LAW/MODEL, P1)

For adiabatic two-domain exchange Φ_hot=ṁ_h(h_h,in−h_h,out), Φ_cold=ṁ_c(h_c,out−h_c,in), Φ_hot=Φ_cold≥0. For steady counterflow exchanger with valid uniform UA:
$$a=T_{h,in}-T_{c,out},\quad b=T_{h,out}-T_{c,in},\quad
\Phi=UA(a-b)/\ln(a/b).$$
Both terminal approaches positive for this model; equal-approach limit a=b. Compare against product minimum approach, temperature/flow/pressure envelopes. Alternative effectiveness-NTU method: C_h=ṁ_h c_p,h, C_c=ṁ_c c_p,c, C_min=min(C_h,C_c), C_r=C_min/C_max, NTU=UA/C_min, Φ=ε_HX C_min(T_h,in−T_c,in). For ideal counterflow constant properties and C_r≠1, ε_HX=[1−exp(−NTU(1−C_r))]/[1−C_r exp(−NTU(1−C_r))]; for C_r=1, ε_HX=NTU/(1+NTU). Requires C_min>0, 0≤ε_HX≤1 and correct arrangement. No fluid mixing, enforce hydraulic mass isolation and separate pressure laws.

### PLANT-006 — Hydronic storage and buffer (LAW/MODEL, P2)

Well-mixed storage of constant mass M and c_p:
$$M c_p\,dT/dt=\sum_{in}\dot m_j c_p(T_j-T)+\Phi_{source}-UA(T-T_a)-\Phi_{external}.$$
Mass entering equals exiting; avoid counting withdrawal twice if enthalpy flow already represents it. Use stratified layered storage for actual temperature zones, charge/discharge and mixing dynamics when required; initial state, controls and time integration must be specified. Heat stored E=M∫c_p dT at constant pressure. Storage cannot be a perpetual steady energy source.

### PLANT-007 — Static and absolute pressure, expansion and cavitation (LAW/PROFILE, P1 release gate)

Hydrostatic equilibrium dp/dz=−ρg. A separate fill pressure/expansion vessel boundary sets actual static pressure (gauge/absolute), not the arbitrary hydraulic solver datum. For a known closed filled mass and constant vessel volume outside the expanding fluid, ideal liquid volume change from cold to hot: ΔV=M[1/ρ_hot−1/ρ_cold] (account for different pipe/vessel expansion where required). Volume V_liquid=ΣπD_i²L_i/4+verified equipment contents. Gas cushion illustrative relation p_abs V_gas^n=constant only for its declared polytropic model; actual precharge, permissible pressure, reserve, safety valve, vessel sizing and installation require a reviewed applicable EN 12828 or regional procedure and verified equipment.

At pump suction, available NPSH for a defined inlet datum is (p_suction,abs−p_vap(T))/(ρg)+v_suction²/(2g); compare against the pump's specified required NPSH plus reviewed margin at actual flow, only if using the matching datum. No design approval without pressure, vapor/freezing checks, safety components and qualified pressure limits. Protection design and installation are not reducible to these screening equations.

## 7. Radiators, convectors and mixed rooms

### RAD-001 — Qualified radiator output (DATA/MODEL, P0)

$$\Phi_{rad}=\Phi_N(\Delta T_{char}/\Delta T_N)^{n_c}.$$

Use exact product test convention (often arithmetic mean excess ((T_in+T_out)/2−T_room), but use logarithmic mean only if characteristic uses it). Nominal power Φ_N, reference excess, exponent, allowed range, flow/connection corrections, wall clearance, enclosure, fitting and temperature limits come from authorized product data. Use valid multiparameter curves when required. Never extrapolate, assume all nominal ratings or all exponents are identical, or automatically add hydronic and electric powers. [S13]

### RAD-002 — Coupled actual output (LAW/MODEL, P0)

$$\dot m(h_{in}-h_{out})=\Phi_{rad}(T_{in},T_{out},T_{room},\text{product},\dot m,\dots).$$

At fixed inlet and actual flow solve the outlet and characteristic together within product validity and passive receiver bounds. Fixed inlet/outlet instead implies a required flow derived from power; do not cap flow using credited watts while retaining unchanged characteristic power at the same temperatures. Flow and radiator pressure loss then follow HYD-005/006 and full network solve. Thermostatic control changes actual flow, not heat output independently. If no valid product data, capacity remains unverified even if an imposed transport target can be calculated. In a one-pipe bypass solve actual split, emitter loss and downstream mixing. Two-pipe and multi-storey manifolds use same equations.

### RAD-003 — Mixed and assisted systems (LAW/DATA/PROFILE, P0/P1)

Use UFH-009 allocation and signed energy accounting. Floor plus radiator **actual** useful heat plus other delivered heat equals room delivered heat (only non-overlapping contributions). Distinguish useful, available, credited and unmet. For fan-assisted/electric/dual-fuel products use a reviewed mode and power map, electrical input and interaction, not additive nominal ratings. Room with radiator-only demand and no real hydraulic boundary/pressure-loss data is not hydraulically verified.

## 8. Coupled calculation, optimization and outputs

### SYS-001 — Joint residual problem (NUM/LAW, P0)

For each connected fluid domain solve an explicit set of unknown flows, pressures, enthalpies/temperatures, source outputs, valve/control states and (where applicable) surface-field variables. Use residuals:
- R_mass,i = Bṁ+s [kg/s];
- R_pressure,e = Π_from−Π_to−d_e [Pa] (variable density uses segment hydrostatics);
- R_energy,e = ṁ(h_in−h_out)−Φ_exchanged [W];
- R_mix,i = incoming enthalpy power−outgoing enthalpy power+node heat/work [W];
- R_surface,i = conductive/convective/radiative boundary energy imbalance [W];
- R_controller = defined control error or active-boundary constraint in its own units.

Evaluate fluid properties and flow directions per branch; apply physically consistent control saturation, check valves and source boundaries. Keep a pressure datum per domain. For constant-property passive systems existing cycle solver is suitable within validated scale; for larger variable-property systems use qualified sparse/robust nonlinear or partitioned iteration. A nested solve (hydraulic ↔ thermal ↔ control) must close all final residuals together, not just each isolated iteration. Rescale equations for numerical conditioning but report dimensional residuals. Convergence of one subsolver is insufficient.

### SYS-002 — Solver tolerance and robustness (NUM, P0)

Explicit absolute + relative tolerances for every residual group, normalized by a documented characteristic scale (not by a possibly zero target). For test R require |R|≤ε_abs+ε_rel·scale. Existing research solver uses 10⁻⁵ Pa cycle residual and 10⁻⁹ kg/s nodal mass residual; its constant-property surface inverse solver uses 10⁻⁷ W or Pa absolute + 10⁻⁸ relative for boundary residuals. These are numerical targets from current code, not accuracy guarantees or universal physical tolerances. Review practical scaling separately, retain independent reference tolerances, disclose actual residuals and numerical precision. Check finite values, active inequalities, valid brackets, rank, stalled iteration, bounds, zero/reversal, max iterations, time and memory. No acceptance on residual failure. Preserve failed inputs and distinguish non-convergence from proven infeasibility.

### SYS-003 — Constraints (LAW/DATA/PROFILE, P0)

Candidate x contains chosen products, topology, geometry, pitches, circuit splits, manifold location, temperatures, source settings and valves; state y solves SYS-001. Enforce:
- valid physical geometry, actual active area, connected routes, diameter/pitch/bend/length/installation/product limits;
- valid liquid state, source/valve/pump/pressure and fluid ranges;
- surface temperatures, coverage policy, pressure/velocity/gradient limits from actual profile;
- all conservation residuals and locked variables;
- product data/assembly compatibility and source availability.
Allow explicit desired under/overcoverage, but distinguish soft target, required minimum/maximum and hard product or safety constraints. No weighted objective can compensate for violated hard constraints. Unknown limit requires review; never silently pass it.

### SYS-004 — Multiobjective design (NUM/MODEL, P1)

Solve feasible candidates for physical state first. Example objective vector:
$$\mathbf f(x)=(\Phi_{unmet},\Phi_{over}, L_{total},\Delta p_{required},P_{el},C_{material},D_{comfort},\dots).$$
For design point use deficits in W; time-integrated deficits in Wh/J only when time-series provided. Material cost Σ(unit_cost_j·quantity_j), use sourced units/currency/date and account for fittings/devices; pump energy from PLANT-002, not pressure alone. Compare nondominated alternatives (Pareto front). If using weighted scalar objective, normalize unlike units by documented reference scales and preserve weights and locks. Rank feasible candidates only; explain failures per constraint and actual/limit. Deterministic tie-breakers, search bounds, seeds, rejected counts, unresolved candidates and baseline must be recorded. Finite candidate enumeration does not prove global optimum outside searched domain.

### SYS-005 — Sensitivity, uncertainty and reproducibility (NUM/MODEL, P1)

For continuous inputs, local sensitivity ∂y/∂x≈[y(x+δ)−y(x−δ)]/(2δ) where both perturbations remain feasible; use one-sided or separate discrete alternatives when not. Dimensionless normalized sensitivity (x/y)∂y/∂x defined only for nonzero scale. Re-solve the entire dependent model at each perturbation. Do not assume linearity near control saturation or routing changes. Propagate documented uncertainty with intervals/scenarios; probability claims require justified distributions. Store input snapshot, all product hashes, algorithm version, profile, tolerances, selected alternative, residuals and output hash. Same data/method should yield equivalent physical output independent of host/display units.

### SYS-006 — Planner-facing parameter roles (P0)

| Role | Examples |
|---|---|
| Physical constants/definitions | g, σ, π, mass/energy conservation, SI conversion |
| Geometry-derived | active area, pipe length, actual bends, pipe clearance, face area, room volume |
| Product/source data | pipe ID/OD, roughness, λ, qualified characteristic, K_v map, efficiency map, limits |
| Project/boundary inputs | design climate, room setpoint, assembly, fluid, source temperature/pressure, available area |
| User design choices | pipe/system selection, allowed pitch/layout, coverage target, circuit split, control mode, locks |
| Solved dependent outputs | actual flow, outlet temperature, useful output, down loss, pressure loss, pump operating point |
| Norm/profile parameters | applicable temperature/pressure/comfort and verification constraints |
| Measurements | actual flow/temperature/pressures, installation configuration with timestamp/device/uncertainty |

In the circuit table mark roles automatically; dependent cells may change only by switching operating modes or solving a consistent constraint. All edits invalidate relevant calculated outputs and recalculate affected system. Batch edits must be atomic, undoable and traceable. Report room/circuit IDs, actual vs target, inherited value source, measured vs computed, reasons for limits and uncertainty. Provide formula inspection using rule ID and parameter values.

## 9. Optional future extension: surface cooling and operational simulation (P2)

Cooling is NOT enabled by changing the sign of a heating-only characteristic. Add validated cooling curves, sign conventions, air humidity, latent load, dew-point/condensation protection, control and comfort model. From partial vapor pressure p_v=φ p_sat(T_air), T_dew=p_sat⁻¹(p_v) (relative humidity φ expressed as fraction, saturation relation valid for relevant range); require minimum local exposed surface temperature above dewpoint plus a reviewed margin and fail-safe controls. Resolve moisture/airflow and heat balance including storage. This preview rule is only a requirement for future models, not permission to design radiant cooling with unqualified inputs.

## 10. Verification fixtures: independent expected values

All fixtures below are **synthetic**, no product or normative approval inferred. Use independent reference implementation/test files; do not compute expected values by calling the code under test. Values rounded here; calculate unrounded expected values from the stated inputs with independent arithmetic. Match status and conservation as well as output. Add source-specific cases before engineering acceptance.

| Test ID | Rule(s) | Synthetic inputs and independently checkable expected result |
|---|---|---|
| T-001 | PHY-003 | 120 L/h = 0.00003333333333 m³/s; 20 °C = 293.15 K; 15 kPa = 15000 Pa. |
| T-002 | GEO-001–004 | Rectangle 4×5 m =20 m²; exclude 2 m² ->18 m². Four straight 2 m runs + three half-turns r=0.10 m -> 8+0.3π=8.942478 m. Leads 2 m each ->12.942478 m. |
| T-003 | LOAD-001/002 | 10 m² gross wall, 2 m² window, wall R_A=2.5 m²K/W and U_window=1.5 W/m²K, ΔT=30 K: opaque 96 W, window 90 W, total 186 W. |
| T-004 | LOAD-003 | ψ=.10 W/mK, L=8 m, χ=.2 W/K, ΔT=30 K -> 30 W. |
| T-005 | LOAD-005/008 | G=10 W/K between 22 and 18 °C rooms: +40 W and −40 W; building sum=0. Buffer between 20 °C (G=10) and 0 °C (G=30), no gains ->5 °C. |
| T-006 | LOAD-006 | V=100 m³, n=.5/h, ρc_p=1224 J/m³K, ΔT=30 K ->510 W. Split airflow 10 m³/h untreated +40 m³/h at η=.75 ->204 W. |
| T-007 | THM-001/002 | Φ_water=1000 W, ΔT=5 K, c_p=4180 J/kgK, ρ=1000 kg/m³ ->ṁ=.04784688995 kg/s, 172.2488038 L/h. |
| T-008 | THM-004 | .1 kg/s at 40 °C +.2 kg/s at 25 °C equal c_p ->30 °C and .3 kg/s. |
| T-009 | THM-005 | T_in=40 °C, T_a=20 °C and UA/(ṁc_p)=ln 2 ->30 °C outlet; Φ=ṁc_p·10 K. |
| T-010 | UFH-001–004 | A=20 m², supply 40 °C, return 30 °C, room 20 °C, below 15 °C, q_ref=50 W/m² at 15 K, n_c=1.1, effective water-to-below R_A=2 m²K/W, c_p=4180, ρ=998: ΔT_lm=14.42695041 K, upward=958.057572 W, downward=195.761519 W, water total=1153.819091 W, inlet flow≈99.5711214 L/h. |
| T-011 | UFH-005 | Use T-010's inlet flow as fixed-flow input -> recover 30 °C return; use its upward output as target -> recover same T_R/flow. Pressure mode with independent pipe loss -> same operating point; out-of-range target must reject. |
| T-012 | UFH-009/RAD-003 | Target 1000 W; actual floor 650 W + actual radiator 200 W =850 W, 85% coverage, deficit 150 W. If requested ratio=.9 then goal 900 W and deficit 50 W; base-load ratio still .85. |
| T-013 | HYD-003 | μ=.001 Pa·s, L=10 m, Q=10⁻⁶ m³/s, D=.012 m, ζ=0, ρ=998 ->laminar drop=19.64875841 Pa. Re<2000; reverse Q reverses sign. |
| T-014 | HYD-006 | Q=120 L/h, K_v=.5 m³/h at water reference, ρ=998 ->5748.48 Pa. Recover K_v from flow/drop. |
| T-015 | HYD-008/009 | Two parallel quadratic branches R_1=4R_2 at same Δp ->Q_1/Q_2=.5; same sign, total equals sum. Two series resistances R and 2R ->3R. Closed constant-density loop net elevation term zero. |
| T-016 | PLANT-002 | Actual head equivalent to 30 kPa and flow .5 m³/h ->P_hyd=4.1666667 W; η=.4 ->10.4166667 W input. |
| T-017 | PLANT-003 | Equal c_p, hot 50 °C, recirculated 30 °C, desired 35 °C ->hot mass fraction .25; 55 °C target without additional heat infeasible. |
| T-018 | PLANT-005 | Counterflow hot 50→40 °C, cold 20→30 °C, C_h=C_c=100 W/K ->1000 W, equal terminal differences 20 K, UA=50 W/K. |
| T-019 | RAD-001/002 | Rated 1000 W at 50 K, exponent=1.3, same characteristic convention at 25 K ->1000·.5^1.3≈406.126 W. Fixed-flow root must simultaneously satisfy enthalpy equation; deliberately insufficient flow must not return unchanged rated power. |
| T-020 | SYS-001/002 | Two-pipe and one-pipe mixing, reversed flow, wrong datum, disconnected/singular network, insufficient pump, missing fluid/product, zero target, zero spread and infeasible geometry. Require explicit statuses and independent conservation residuals. |

Mandatory additional verification:
1. Compare existing test suite and CLI surface/building/network cases with independent Python or engineering reference calculations at fixed valid inputs; preserve all regressions.
2. Test numerical behavior at regime transitions, near equal logarithmic temperatures, near-zero flow, invalid phase, fluid table edges, high/low resistances, control saturation and nonmonotone candidates.
3. Validate real floor systems against legally usable manufacturer/test datasets for multiple pitches, pipe diameters, build-ups, return temperatures, flow and downward heat; include local peaks and pattern/zone cases. Validate real radiator and valve/pump data independently.
4. Obtain licensed DIN/EN calculation cases (room, building, slabs, soil, ventilation, unheated zones, heating-up) with independent reviewer. Normative factors and method versions become explicit profile records.
5. Link calculated results across standalone, CLI and Revit snapshots; compare same revision and units, including uncertainty/invalid states. Native Revit host and Windows/macOS UI validation separate.
6. Establish acceptable accuracy and validity ranges before releasing a method; tolerances for numerical convergence alone are not physical accuracy. Perform mesh/step refinement and benchmark scale, document disagreements and independent review decision.
7. Test complete end-to-end: building → room design load → actual mixed emitters → realistic manifold/plant → balancing → accepted revision → reports, including an impossible case and recovery from missing input.

## 11. Evidence and normative profile register

Public sources below serve as references for the rule families and scope; they do not supply licenses to reproduce protected normative methods or manufacturer tables. Confirm editions, amendments, local adoption, access and allowed usage at implementation/release date. The German first-release profile is the initial target; US and other profiles are separately reviewed. No profile passes by default. Threshold precedence (legal/contract/product/project) must be defined and conflicts block a positive verdict.

| Ref | Source | Purpose |
|---|---|---|
| S01 | [DIN EN 12831-1:2017-09](https://www.dinmedia.de/en/standard/din-en-12831-1/261292587); [DIN/TS 12831-1:2020-04](https://www.dinmedia.de/de/vornorm/din-ts-12831-1/316645651) | German room/building design heating-load procedure and national supplement; exact method requires licensed review. |
| S02 | [DIN EN 1264-2:2021-08](https://www.dinmedia.de/de/norm/din-en-1264-2/332537063); [DIN EN 1264-3:2021-08](https://www.dinmedia.de/en/standard/din-en-1264-3/332537135) | Thermal-output determination and dimensioning; review other applicable parts and product conditions. |
| S03 | [ISO 11855-2:2021](https://www.iso.org/standard/74683.html) | Embedded heating/cooling capacity; check amendments and applicable method. |
| S04 | [ISO 6946:2017](https://www.iso.org/standard/65708.html) | Thermal resistance and transmittance for relevant building components; scoped exclusions. |
| S05 | [ISO 13370:2017](https://www.iso.org/standard/65716.html) | Ground heat transfer; not generic U×A to an arbitrary ground temperature. |
| S06 | [ISO 10211:2017](https://www.iso.org/standard/65710.html) | Detailed thermal bridges and surface-temperature calculations. |
| S07 | [IAPWS IF97](https://iapws.org/technical-guidance/release/IF97-Rev); [IAPWS viscosity release](https://iapws.org/technical-guidance/release/viscosity) | Water property sources; add conductivity and appropriate mixture references separately. |
| S08 | [EnergyPlus radiant system engineering reference](https://energyplus.readthedocs.io/en/v26.2.0/guides/engineering-reference/18.1-radiant-system-models.html) | Independent physical modelling reference for water/slab interaction and mixing; not German sizing compliance. |
| S09 | [DOE Fundamentals Handbook, conduction chapter](https://engineeringlibrary.org/reference/conduction-heat-transfer-doe-handbook) | Basic heat transfer and resistance. |
| S10 | [US EPA EPANET 2.2 User Manual](https://nepis.epa.gov/Exe/ZyPURL.cgi?Dockey=P10113EM.txt) | Independent network hydraulic foundations, Darcy–Weisbach and regime handling. EPANET is not a complete hydronic thermal validation. |
| S11 | [Spirax Sarco control valve capacity](https://www.spiraxsarco.com/learn-about-steam/control-hardware-electric-pneumatic-actuation/control-valve-capacity) | General capacity coefficient convention and application limits. |
| S12 | [US DOE circulator pump document, affinity laws](https://www.energy.gov/sites/default/files/2021-04/circulator-pumps-rfi.pdf) | Hydraulic pump speed, head, power scaling. |
| S13 | [DIN EN 442-2:2015-03](https://www.dinmedia.de/en/standard/din-en-442-2/207503152) | Radiators/convectors test and rating; qualified actual product characteristic required. |
| S14 | Candidate profile families EN 12828, EN 14336, EN 215, EN 16430, VDI 2035, VDI 3805; applicable local law and commissioning forms | Verify editions/rights/scope. Do not implement from names alone or infer safety/installation acceptance. |
| S15 | Candidate regional profile families ASHRAE, ACCA and adopted local codes (USA/Canada), applicable national standards for other markets | Separate method, units, local adoption, reference cases and reviewer; no assumption of equivalence to DIN. |
| S16 | [LoopFORGE mathematical foundations](https://github.com/christian-ri/LoopFORGE/blob/96f36d0/docs/engineering/mathematics.md); [building methods](https://github.com/christian-ri/LoopFORGE/blob/96f36d0/docs/engineering/building-calculation.md); [standards register](https://github.com/christian-ri/LoopFORGE/blob/96f36d0/docs/standards.md) | Existing research implementation, constraints and open acceptance gates. |
| S17 | [DOE handbook, Bernoulli equation](https://engineeringlibrary.org/reference/bernoullis-equation-fluid-flow-doe-handbook) | Extended mechanical energy balance and head losses. |
| S18 | [NIST CODATA Stefan–Boltzmann constant](https://physics.nist.gov/cgi-bin/cuu/Value?sigma); [DOE handbook, convection](https://engineeringlibrary.org/reference/convection-heat-transfer-doe-handbook) | Thermal radiation constant and convection fundamentals. |
| S19 | [MIT 10.302 heat transfer review](https://web.mit.edu/10.302/www/Fall1999/review2.pdf) | Fully developed laminar tube heat transfer under the specified ideal wall conditions. |

## 12. Implementation sequence for Codex

Follow AGENTS.md; read existing architecture, requirements and tests before changing contracts. Map rules to actual code first and keep BACKLOG.md and DEVELOPMENT_STATE.md consistent. Do not implement a second competing calculation kernel.

1. **Audit and register:** index rule IDs, implementation paths, available test IDs and status. Separate approximate/synthetic models from qualified physics. Do not mark a rule complete from this document alone.
2. **Core safety and contracts:** PHY rules, typed explicit units, geometry measures, source/provenance and revision/state diagnostics. Fix misleading radiator-only and mixed capacity states; zero-load and missing data cases.
3. **Building loads:** consolidate LOAD-001–008 in shared checked service; geometry/ground/airflow/profile gaps remain explicit. Acquire independent S01/S04–S06 cases in parallel.
4. **Heating circuits:** integrate UFH-001–005, UFH-009/010 and FLU-001/002, THM-001–004 into storey workflow, all operating modes and product dimensions. Replace synthetic pitch-resistance model in accepted design; keep explicitly labeled screening only if needed. Resolve medium-vs-pipe-plane lower path. Implement exact lead/zone energy accounting.
5. **Actual network:** HYD-001–010, PLANT-001–005 and RAD-001–003; real manifold/valve/pump characteristics, radiator and multi-storey coupling, critical path and valve settings. Do not emulate desired flows with fabricated product curves.
6. **Geometry and surface fields:** GEO-005/006, UFH-006–008, THM-005; physical route patterns, verified clearances, spatial surface output and maximum temperatures. Do not claim average temperature meets peak limit.
7. **Solver and design table:** SYS-001–003/006, full flow, load, temperature/pressure coupling, parameter locks and explicit editable modes, stale data and constraint diagnostics. Keep UI simple; show formulas by stable ID on demand.
8. **Optimization:** SYS-004/005; compare allowed geometries, pipe products, operating points and alternatives after physical feasibility; document limits.
9. **Release gates:** PLANT-007 and all relevant product, normative, independent review and host verification; unify exports and documentation. No release approval merely because unit tests pass.
10. **Optional expansions:** dynamic loads, leakage, cooling/storage and regional profiles only with dedicated methods and qualified verification. Retain the rulebook as versioned architecture-level engineering contract.

For each completed task: link changed code, exact rule IDs, independent tests and remaining limitations. Run dotnet build -c Release and dotnet test -c Release; exercise CLI and tests/reference.py for hydraulic changes. Keep logs concise. No undocumented changed coefficients or silent changes to physics. Changes to this rulebook require a documented rule revision, migration impact and regression evidence.


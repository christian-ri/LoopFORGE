# Mathematical foundations

The following methods are research implementations for small, single-phase, steady circuits with user-specified constant density ρ, heat capacity cₚ and dynamic viscosity μ. The benchmark fluid is synthetic. No fluid-property database, expansion vessel, cavitation, transients, buoyancy from variable density, pipe heat losses or compliance factors are included.

## 1. Signed multigraph

A column of the incidence matrix B has −1 at the tail and +1 at the head. Reference orientations are arbitrary. A connected network with n vertices and m paths has m−n+1 independent cycles. Breadth-first traversal constructs a spanning tree. Each remaining edge closes a cycle with its tree return path. Let C contain those oriented cycle columns. Then BC = 0. For a sealed domain without external mass flows,

```text
q = Cx                     volume flow [m³/s]
B (ρq) = 0                 mass continuity [kg/s]
hᵢ = pᵢ + ρgzᵢ              piezometric pressure [Pa]
h_from − h_to = dₑ(qₑ)     oriented pressure law [Pa]
F(x) = Cᵀ d(Cx) = 0        loop energy residual [Pa]
```

The solver accumulates updates in the column space of C and recomputes mass imbalance independently. Recover static pressures from the tree with p at the datum set to zero. Gravity g = 9.80665 m/s² cancels around closed paths at constant density. Elevation affects local pressure and does not add a circulation head requirement.

## 2. Component laws

- Circular pipe, inner diameter D, length L, absolute roughness ε, local loss sum K. Velocity v = 4q/(πD²), Reynolds number Re = ρ|v|D/μ. Darcy–Weisbach gives d = (fL/D + K)ρv|v|/2. At rest d = 0 and f is undefined. For Re ≤ 2000, f = 64/Re. This yields Hagen–Poiseuille loss 128μLq/(πD⁴) for K = 0.
- For Re ≥ 4000 solve the Colebrook relation u = −2 log₁₀(ε/(3.7D) + 2.51u/Re), f = 1/u². Start u = 6, stop on a change ≤ 10⁻¹², at most 30 iterations. Accept 0 ≤ ε/D ≤ 0.05 in this implementation. For 2000 < Re < 4000 blend 64/Re and the turbulent expression at the current Re using w = t²(3−2t), t = (Re−2000)/2000. This smooth transition is a modelling choice with appreciable physical uncertainty.
- The liquid valve convention uses the supplied Kv in m³/h at 1 bar with a reference density of 1000 kg/m³. The constant SI resistance is 10⁵(ρ/1000)(3600/Kv)². Multiply by q|q|. This model excludes cavitation, viscosity corrections and pressure-independent regulation.
- An emitter or generator is a positive lumped Rq|q| resistance with R in Pa·s²/m⁶. A pump uses d = aq|q|−p₀. Signed continuation only supports numerical trials. Reject a final reverse flow or negative delivered head beyond solver tolerance. The available operating envelope is illustrative. Pump hydraulic power is −dq in W. Electrical input requires efficiency data.

**References.** [DOE head-loss chapter](https://engineeringlibrary.org/reference/head-loss-fluid-flow-doe-handbook), [EPA EPANET 2.2 manual, sections 3 and 13](https://nepis.epa.gov/Exe/ZyPURL.cgi?Dockey=P10113EM.TXT), [liquid valve capacity definition](https://www.spiraxsarco.com/learn-about-steam/control-hardware-electric-pneumatic-actuation/control-valve-capacity). The EPA source gives context on regimes and network equations. The present cycle basis, Colebrook iteration and transition formula are independent implementation choices.

## 3. Nonlinear solution

Start with zero flow. Use J = Cᵀ diag(d′) C. Central differences use a perturbation max(10⁻¹⁰, 10⁻⁵|q|) m³/s, with a 10⁻⁶ m³/s probe at exactly zero for the trial Jacobian. This regularizes the initial slope only. The physical residual is unchanged. Solve Jδ = F by dense elimination with partial pivoting. Pivots at or below 10⁻¹⁴ times the largest absolute initial matrix entry are rejected.

Backtrack q ← q − αCδ from α = 1 by halves through 2⁻²⁴ until the infinity norm of F decreases. The default cap is 80 iterations. Require maximum cycle residual ≤ 10⁻⁵ Pa and maximum nodal imbalance ≤ 10⁻⁹ kg/s. Non-finite results, rank failure, stagnation and exhausted iterations cannot be accepted as convergence. A bridge in a closed domain would have zero steady through-flow. This prototype rejects bridges to expose incomplete circuits.

## 4. Thermal transport and balancing

Given imposed load P and design spread ΔT, q* = P/(ρ cₚ ΔT). This is a target, never a prescribed operating point. For each discrete valve combination, solve the full graph and minimize max | |q|/q* − 1 | over emitters. At ties retain the original or earliest minimum. Enumerate at most 4,096 combinations. Re-solve the selected case. Report failures and deviations against the user-supplied tolerance. Unresolved candidates preclude a proof of infeasibility.

Using solved flow direction, each path has heat capacity rate k = ρ|q|cₚ [W/K]. An emitter outlet is Tᵢₙ − P/k. A generator sets its outlet to its specified supply temperature. At a junction j solve (Σk)Tⱼ = Σ(k Tₒᵤₜ) over all incoming paths. This linear system preserves energy at bypass merges. Reject a missing temperature boundary or flow magnitude below 10⁻¹² m³/s for the transport calculation. The summed heat added must close within 10⁻⁵ W. Source capacity comparisons use 10⁻⁶ W slack. The result is a fixed-load scenario, with no assurance of heat emission at the required temperatures.

The v1 radiator characteristic is P = Pᵣ[(Tmean−Troom)/ΔTᵣ]ⁿ for the specified arithmetic-mean convention and declared range. Require outlet above room temperature. Select the least adequate output that fits. Diameter alternatives use a common trial bore on designated pipes. Rebalance, evaluate temperature, then screen all pipes against user velocity and total drop per length limits and screen all emitters. The nondominated subset minimizes scoped pipe cost and pump hydraulic power among those candidates. Lower flow can reduce calculated power within the balance tolerance. The screen does not imply a lifecycle optimum.

**Reference.** [EnergyPlus engineering reference, water heat balance](https://energyplus.readthedocs.io/en/stable/guides/engineering-reference/18.1-radiant-system-models.html). Radiator coefficients, limits, pump curves and costs in the repository are synthetic inputs.

## 5. Panel geometry

Inset the rectangular free area by the specified wall clearance plus half the outside diameter. For each orientation and pitch s let W be the remaining longitudinal span and H the transverse span. Center N = floor(H/s)+1 parallel lanes. Connect them with N−1 tangent half-circles of radius r = s/2. For W > s, centerline length is N(W−s)+(N−1)πr. Alternating turn sides keep bends in distinct strips. Check pitch, pipe outside diameter, radius and the panel pressure budget, using K = (N−1)K_bend. The bound of 1,000 lanes and 100 pitch options is computational. Rank by panel length, without claiming thermal coverage. SVG coordinates use a downward y-axis. These analytic shapes exclude obstacles and connection leads. See [research gates](../research.md).

## 6. Preview 0.2 methods and limits

The default hydraulic solve remains dense. The experimental sparse path assembles the upper triangle of the same cycle Jacobian by accumulating the products of cycle signs and incremental resistance at each active edge. Symmetric elimination requires a positive pivot above 10⁻¹⁴ of the matrix scale. An ill-conditioned candidate remains unresolved. Every valve tuple is solved independently. The final tuple is solved again.

A speed ratio s scales the pump shutoff term by s² at the given quadratic coefficient. Electrical input is estimated only with a supplied efficiency. A pipe with overall conductance UA and fixed ambient Ta follows Tout = Ta + (Tin − Ta) exp(−UA / (ρ |q| cₚ)). The [thermal checks](../../tests/LoopForge.Tests/Reference/OperatingPointChecks.cs) compare the exponential against the branch result.

Emitter capacity is the root of P = Pr ((Tin − P/(2ρ|q|cₚ) − Troom)/ΔTr)ⁿ. Bisect only in the permitted mean excess interval and above the room-temperature outlet bound. Cap energy withdrawal by demand where the root exists. With no valid curve retain the imposed-load calculation and flag capacity as unknown. Iterate with 0.65 relaxation to 10⁻⁶ W, stable product resistance and relative fluid-property change at most 10⁻⁸, up to 60 passes. Optional fluid data use linear interpolation along temperature and fraction at one network mean state. There is no extrapolation. This is a reduced model.

Load is Σ UAΔT + Σ ψLΔT + V̇ Cvol ΔT using supplied surfaces, linear bridges and incoming air. The controlled two-domain check transfers the secondary source duty to a separate primary sink. It compares terminal differences a, b to an input minimum and requires UA ≥ Q ln(a/b)/(a−b) for positive approaches, with equal-temperature-difference limit Q/a. Insufficient conductance rejects that operating point.

The slab study discretizes a planar sheet with insulated perimeter. Each cell has lateral conductance k_sheet times shared edge length over centre distance. Its other conductances are cell area over cover plus film resistance, area over lower resistance and pipe length times linear pipe conductance. Solve the conductance-weighted temperature average by Gauss–Seidel on N² and (2N)² cells. The surface temperature uses the film fraction of the upper resistance. Reject a sweep limit of 15,000, updates above 10⁻⁹ K or an energy imbalance above 10⁻⁵ W. Report the grid difference, peak temperature and shortfall. No convergence order, spatial demand, depth-resolved field or construction suitability is inferred. All example values are synthetic.

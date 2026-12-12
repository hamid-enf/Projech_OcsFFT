# Coupled resistor DC self-heating and hot-resistor Johnson noise

Continuation after e4dc47f; schema remains 24. Source implementation and unexecuted
verification specifications only. NO build/CI/self-test/Windows acceptance claim.

## Existing models are solved, not new coefficients invented

`ElectrothermalDcAnalysis.Solve` consumes PassiveNetwork's EXISTING attributed
ResistorThermalBinding objects (Rtheta, Ctheta, TmodelMax, nominal R and TCR).
No thermal model is auto-created for an unconfigured resistor. Other parts,
parasitic resistors and source series resistances remain at ambient unless they
have their own supported explicit thermal binding. The model balances only each
bound resistor's MAIN primitive power, not arbitrary dissipation across its whole
package equivalent circuit.

For every configured bound resistor:

    R(T) = R25 * (1 + alpha*(T-25 C))
    P(Tall) = Vmain(Tall)^2 / R(T)
    F(Tall) = T - Tambient - Rtheta*P(Tall) = 0

The electrical DC circuit is re-solved at EVERY thermal trial. Thus current,
diode bias and voltage distribution respond to all hot resistances together.
This is not a one-shot estimate using cold I^2R. Existing material-state validity
and diode DC equations participate through the shared operating-point solver.
This static API does NOT implement PSU regulator/protection active-set equilibrium:
its UI refuses connected dynamic supply/generator analyses, as the noise path does.
It is for configured independent DC voltage/current sources and supplied models.

## Nonlinear solve and refusal

At most 16 masses and 60 thermal Newton iterations. A finite-difference residual
Jacobian (one-sided 0.001 K or smaller in-range perturbation) captures electrical
coupling. Up to 24 line-search halvings require strictly decreasing max thermal
residual. Only temperatures between each binding's ambient and declared ceiling
are admitted; nonpositive TCR resistance, nonfinite states, unsupported material
DC candidates, failed electrical solves and unsolved thermal roots are refused.
No ceiling clipping, subambient self-heating, invented steady state or damage law.

Tolerance is 1e-6 K on the thermal balance residual, not a physical accuracy claim.
A dense work estimate precedes the coupled solves; it is not a wall-clock bound.
Cancellation is checked between trials/Jacobian columns/line-search steps. The
inner DC/Newton/LU factorization itself is not interruptible. No partial state,
source setting, document value, runtime history, clock or thermal temperature is
committed. A model with no thermal bindings returns unchanged elements without an
unnecessary DC solve (preserving the AC-only linear-circuit compatibility path).

Trial validity refusal is conservative. If an intermediate coupled thermal trial
is invalid, the line search may reject it; this is not a guarantee of finding every
valid remote equilibrium or basin. There is no homotopy/global-root search.

## Stability is stated, not silently assumed

The physical single-mass dynamics used by the existing transient is:

    Ctheta*dT/dt = P(Tall) - (T-Tambient)/Rtheta

At equilibrium its local Jacobian is -diag(1/tau)*dF/dT. A positive strictly row-
diagonally-dominant dF/dT is a SUFFICIENT Hurwitz test, based here on a numerical
Jacobian. The readback says when that numerical local check passes. A single-mass
nonpositive derivative is unstable/marginal and is REFUSED. For multiple coupled
masses, failure of row dominance is NOT proof of instability; the returned result
explicitly says local stability is NOT certified. Such a result must not be called
a stable operating point. No eigenvalue interval certification, global stability,
thermal-field simulation or guarantee of reaching the root from every initial
condition is claimed.

Ctheta affects dynamics/stability/time constants, not the static balance equation.
The standalone static result does not preheat TransientSession; Play still starts
configured resistor thermal states at ambient, as before. Multiple physical roots,
thermal runaway, mounting changes, radiation/shared-board convection and damage
require more models/validation than this single-mass-per-resistor approximation.

## Noise integration

The spectrum panel now has an OFF-BY-DEFAULT resistor DC self-heating checkbox.
When enabled, it first solves the configured resistor equilibrium, then re-biases
the diode/material AC circuit with the resulting R(T). Each bound main resistor's
Johnson density uses its own absolute temperature:

    Si = 4*k*(Tbound+273.15) / R(Tbound)

Unbound resistors/source Rs use ambient. The transfer circuit includes those hot
resistances. It would be wrong to change only noise temperature while retaining
a cold transfer, or change R while still using ambient for a hot resistor's PSD.
The equilibrium readbacks/stability qualification accompany the spectrum and CSV.
The default unchecked path and single-frequency whole-circuit audit remain ambient.

Temperatures are FROZEN during the frequency-domain perturbation. This is not the
full dynamic electrothermal incremental impedance or a thermal-fluctuation noise
model. There is no hidden temperature-AC feedback, stochastic thermal transport,
shot/flicker/excess/correlation/quantum correction or manufacturer calibration.
For an uncertified multi-mass equilibrium, the noise prediction is conditional on
that static state, not a claim the physical circuit will settle there.

## UI integration

A separate Resistor DC thermal equilibrium action shows component temperature,
main power, R(T), iteration/residual and stability qualification. It uses existing
background audit cancellation/epoch suppression; Cancel audit applies. Export audit
can save the captured thermal result text. Noise equilibrium controls are session-
only; existing thermal component parameters continue to persist through schema 24.
No source/document edits or transient warm-start are performed by static analysis.

## Verification specifications (registered, NOT executed)

`ElectrothermalDcTests` includes:
- positive-TCR voltage-driven analytic root delta*(1+alpha*delta)=Rtheta*V^2/R25;
- current-driven analytic root delta=Rtheta*I^2*R25/(1-Rtheta*I^2*R25*alpha);
- two electrically coupled heated series resistors versus symmetric closed form;
- hot output Johnson PSD 4*k*T*R for a current-driven bound resistor, showing both
  temperature and R(T) transfer updates; opt-in/cold-default behaviour;
- unchanged original parameters/netlist, cancellation, model-ceiling refusal,
  current-driven thermal runaway and no invented coefficients for unbound models;
- spectrum/CSV retention of equilibrium and stability information.

Only source member/definite-assignment, changed-file syntax, XAML XML/name/event
references and whitespace checks. No executable tests/build/CI/static_checks.py.
The full requested laboratory, material/semiconductor dynamics, uncertainty,
routing/graphics/reference acceptance and final Windows verification remain open.

# The toolbox's generic specs: what every mod keeps, whatever its features. A full acceptance run adds them to the mod's
# own; `oniprobe accept --health` runs only them. Their launches start with every option on, or off, at load (options
# that need a restart included), so they cover every option without a spec per option.
Feature: Mod health

  @every-option-on
  Scenario: Every option on at load
    When 90 seconds of game time pass
    Then no feature is broken
    And every Duplicant is alive

  @every-option-on
  Scenario: Every option turns off and on again in game
    When every option is turned off and on again
    Then no option logged an error doing so
    And no feature is broken

  @every-option-on
  Scenario: A colony played with every option on is saved and loaded
    When 60 seconds of game time pass
    And the colony is saved as "AcceptanceHealth" and loaded again
    And 30 seconds of game time pass
    Then no feature is broken
    And every Duplicant is alive

  @every-option-off @save:AcceptanceHealth.sav
  Scenario: The colony saved with every option on loads with every option off
    When 30 seconds of game time pass
    Then no feature is broken
    And every Duplicant is alive

  @without-mod @save:AcceptanceHealth.sav
  Scenario: The colony saved with every option on loads without the mod
    When 30 seconds of game time pass
    Then every Duplicant is alive

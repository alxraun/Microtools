Feature: microtools smoke
  Smoke scenarios on built-in steps only, at the main menu (no fixture
  needed). Selection is by file name: -pickle-run=microtools-smoke.feature

  Scenario: mod loads and settles after Harmony
    Given mod "brrainz.harmony" is loaded
    Then mod "alx.microtools" is loaded
    And mod "alx.microtools" loads after "brrainz.harmony"

  Scenario: key binding and job defs ship
    Then def "Microtools_ModifierKey" of type "KeyBindingDef" exists
    And def "Microtools_DirectHaul" of type "JobDef" exists
    And def "Microtools_DirectHaul_WorkGiver" of type "WorkGiverDef" exists

  Scenario: test mod ships the Pickle suite
    Given mod "alx.microtools.test" is loaded

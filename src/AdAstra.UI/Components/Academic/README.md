# Academic components

The pieces of the academic-structure screen (P04-UI-05, template `admin-academic-structure`, Tabler tabs + table pattern): the tab strip, the three panels
(terms, subjects, sections) and the four dialogs (one form for year / term / subject / section, the people of a section, the delete confirmation).
They only show what they are given and raise events; the rules and the state live in `AcademicStructureViewModel` (tested) and the service decides what
is allowed. The page `Pages/AcademicStructure.razor` wires them to the view model; `Pages/Specimens/AdminAcademicStructureDefault.razor` feeds the same
components fixed made-up data for the UI-GATE targets.

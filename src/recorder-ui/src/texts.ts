/** All text of the UI. */
export const texts = {
  title: 'Proto Recorder',
  load: 'Load ICD…',
  chooseFile: 'ICD file',
  lightColors: 'Use light colours',
  darkColors: 'Use dark colours',
  loading: 'Loading',
  close: 'Close',
  cancel: 'Cancel',
  confirmLoad: 'Load',
  tryAgain: 'Try again',

  noIcdTitle: 'No ICD is loaded.',
  noIcdHelp: 'Export the project to C# in proto-icd and build it, or use the file baseline.binpb of the project.',
  noSelection: 'Choose a message to see its fields.',
  noMatch: 'No message matches the search.',
  clearSearch: 'Clear search',
  unreachable: 'The program does not answer. Start it again, then try again.',
  unexpectedStatus: (status: number) => `The program answered with an unexpected status ${status}.`,

  trustTitle: 'Load package',
  trustQuestion:
    'This package contains code, and loading it runs the code. Load it only if you trust its source.',
  identityTitle: 'Name and version of the ICD',
  identityName: 'Name',
  identityVersion: 'Version',

  searchLabel: 'Search messages',
  messageList: 'Messages',
  route: (sender: string, receiver: string) => `${sender || 'not defined'} → ${receiver || 'not defined'}`,

  sender: 'Sender',
  receiver: 'Receiver',
  rate: 'Rate',
  rateValue: (hz: number) => `${hz} Hz`,
  notDefined: 'Not defined',
  fields: 'Fields',
  noFields: 'This message has no fields.',

  number: 'number',
  text: 'text',
  yesNo: 'yes/no',
  bytes: 'bytes',
  listOf: (type: string) => `list of ${type}`,
  mapOf: (key: string, value: string) => `map of ${key} to ${value}`,
  range: (min: number, max: number) => `${min} … ${max}`,
  atLeast: (min: number) => `at least ${min}`,
  atMost: (max: number) => `at most ${max}`,
  optional: 'optional',
  oneOf: (group: string) => `one of ${group}`,

  issues: {
    'icd-file-invalid': 'This file is not an ICD. Choose the .nupkg file of an exported project, or baseline.binpb.',
    'icd-package-invalid': 'The package cannot be loaded: {reason}',
    'icd-protobuf-too-new':
      'The package needs Google.Protobuf {needed}, but this program contains {available}. Build the package with an older version.',
    'icd-syntax-unsupported': '{file} does not use proto3. Only proto3 is supported.',
    'icd-without-messages':
      'The ICD contains only structures. In proto-icd, mark at least one item as a message.',
    'icd-not-stored': 'The ICD cannot be saved, so the current one stays: {reason}',
    'icd-in-use': 'The ICD cannot be replaced during a recording or a replay. Stop it first.',
  } as Record<string, string>,
  unknownIssue: (code: string) => `The file could not be loaded (${code}).`,
};

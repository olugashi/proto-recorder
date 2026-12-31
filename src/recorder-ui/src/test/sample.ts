import type { Icd, IcdField } from '../api/types';

export const field = (number: number, name: string, more: Partial<IcdField> = {}): IcdField => ({
  number,
  name,
  kind: 'String',
  typeName: null,
  repeated: false,
  map: false,
  optional: false,
  oneOf: null,
  description: '',
  unit: null,
  min: null,
  max: null,
  ...more,
});

export const sample: Icd = {
  name: 'Bakery',
  version: '1.0.0',
  messages: [
    {
      typeName: 'oven.v1.OvenReading',
      name: 'OvenReading',
      module: 'oven',
      sender: 'Oven',
      receiver: 'Control',
      rateHz: 2,
      address: { parts: { topic_name: 'bakery.readings' } },
    },
    {
      typeName: 'oven.v1.OvenAlarm',
      name: 'OvenAlarm',
      module: 'oven',
      sender: 'Oven',
      receiver: 'Panel',
      rateHz: null,
      address: null,
    },
    {
      typeName: 'shop.v1.Order',
      name: 'Order',
      module: 'shop',
      sender: 'Counter',
      receiver: 'Kitchen',
      rateHz: null,
      address: null,
    },
  ],
  types: {
    'oven.v1.OvenReading': {
      fullName: 'oven.v1.OvenReading',
      description: 'The temperature of an oven.',
      fields: [
        field(1, 'temperature', { kind: 'Double', unit: '°C', min: 0, max: 350 }),
        field(2, 'history', { kind: 'Message', typeName: 'oven.v1.Node' }),
        field(3, 'state', { kind: 'Enum', typeName: 'oven.v1.State' }),
      ],
    },
    'oven.v1.Node': {
      fullName: 'oven.v1.Node',
      description: '',
      fields: [field(1, 'label'), field(2, 'next', { kind: 'Message', typeName: 'oven.v1.Node', optional: true })],
    },
    'oven.v1.OvenAlarm': { fullName: 'oven.v1.OvenAlarm', description: '', fields: [] },
    'shop.v1.Order': { fullName: 'shop.v1.Order', description: '', fields: [field(1, 'bread')] },
  },
  enums: {
    'oven.v1.State': {
      fullName: 'oven.v1.State',
      description: '',
      values: [{ number: 0, name: 'IDLE', description: 'Not heating.' }],
    },
  },
};

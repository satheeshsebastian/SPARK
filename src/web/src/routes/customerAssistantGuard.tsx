import { AssistantCart } from '../pages/AssistantCart';
import { Handoff } from '../pages/Handoff';
import type { RouteDef } from './registry';

export const routes: RouteDef[] = [
  { path: '/assistant/cart', element: <AssistantCart /> },
  { path: '/handoff', element: <Handoff /> },
];

/** Small DOM helpers shared by the widgets. */

export const SVG_NS = 'http://www.w3.org/2000/svg';

/** A 24x24 Material-style icon from a single path. */
export function icon(path: string): SVGSVGElement {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('aria-hidden', 'true');
  const shape = document.createElementNS(SVG_NS, 'path');
  shape.setAttribute('d', path);
  svg.append(shape);
  return svg;
}

export function div(className: string, parent?: HTMLElement): HTMLDivElement {
  const element = document.createElement('div');
  element.className = className;
  parent?.append(element);
  return element;
}

export function span(className: string, parent?: HTMLElement): HTMLSpanElement {
  const element = document.createElement('span');
  element.className = className;
  parent?.append(element);
  return element;
}

/** A round icon button with an accessible name and tooltip. */
export function button(label: string, parent: HTMLElement, className = 'np-button'): HTMLButtonElement {
  const element = document.createElement('button');
  element.type = 'button';
  element.className = className;
  element.title = label;
  element.setAttribute('aria-label', label);
  parent.append(element);
  return element;
}

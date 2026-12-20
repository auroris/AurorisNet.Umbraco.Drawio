import {test} from 'node:test';
import assert from 'node:assert/strict';
import {diagramBlob, editableBytes, maxBytes, readMessage} from '../../src/wwwroot/App_Plugins/AurorisNet.Drawio/bridge.js';

test('a diagram with no Content-Length is read to completion', async () => {
    assert.equal(await (await diagramBlob(new Response('diagram'))).text(), 'diagram');
});

test('an oversized Content-Length cancels the download before the first read', async () => {
    let cancelled = false;
    const stream = new ReadableStream({pull() { assert.fail('unexpected read'); }, cancel() { cancelled = true; }},
        {highWaterMark:0});
    await assert.rejects(diagramBlob(new Response(stream, {headers:{'Content-Length':maxBytes + 1}})), /40 MiB/);
    assert.equal(cancelled, true);
});

test('decoded chunks are capped even when a small Content-Length was supplied', async () => {
    let cancelled = false;
    const chunk = new Uint8Array(1024 * 1024);
    const stream = new ReadableStream({pull(controller) { controller.enqueue(chunk); }, cancel() { cancelled = true; }});
    await assert.rejects(diagramBlob(new Response(stream, {headers:{'Content-Length':1024}})), /40 MiB/);
    assert.equal(cancelled, true);
});

// A PNG file: its signature, then chunks of a length, a four-letter type, data and a checksum the editor does not read.
const text = value => [...value].map(character => character.charCodeAt(0));
function chunk(type, data = []) {
    const bytes = new Uint8Array(12 + data.length);
    new DataView(bytes.buffer).setUint32(0, data.length);
    bytes.set(text(type), 4);
    bytes.set(data, 8);
    return [...bytes];
}
const header = chunk('IHDR', new Array(13).fill(0)), end = chunk('IEND');
const png = (...chunks) => Uint8Array.from([0x89, ...text('PNG\r\n\x1a\n'), ...chunks.flat()]);
const dataUrl = bytes => 'data:image/png;base64,' + Buffer.from(bytes).toString('base64');

for (const [type, keyword] of [['tEXt','mxfile'], ['zTXt','mxfile'], ['iTXt','mxGraphModel']]) {
    test(`a PNG whose ${type} chunk is named ${keyword} is an editable diagram`, () => {
        const bytes = png(header, chunk(type, text(keyword + '\0%3Cmxfile%3E')), chunk('IDAT', [1, 2, 3]), end);
        assert.deepEqual(editableBytes(dataUrl(bytes)), bytes);
    });
}

test('a PNG without the drawing is refused before it is uploaded', () => {
    const refused = /does not contain an editable diagram/;
    assert.throws(() => editableBytes(dataUrl(png(header, chunk('IDAT', [1, 2, 3]), end))), refused);
    assert.throws(() => editableBytes(dataUrl(png(header, chunk('tEXt', text('Software\0draw.io')), end))), refused);
    assert.throws(() => editableBytes(dataUrl(png(header, chunk('tEXt', text('mxfiles\0%3Cmxfile%3E')), end))), refused);
    assert.throws(() => editableBytes(dataUrl(png(header, chunk('IDAT', text('mxfile\0%3Cmxfile%3E')), end))), refused);
    // A file cut short, and a drawing after the end of the image, which no PNG reader would find.
    assert.throws(() => editableBytes(dataUrl(png(header, chunk('tEXt', text('mxfile\0%3Cmxfile%3E'))))), refused);
    assert.throws(() => editableBytes(dataUrl(png(header, end, chunk('tEXt', text('mxfile\0%3Cmxfile%3E'))))), refused);
});

test('the image ends at its first IEND chunk', () => {
    const drawing = chunk('tEXt', text('mxfile\0%3Cmxfile%3E'));
    // A second IEND after the drawing does not bring it back into the image.
    assert.throws(() => editableBytes(dataUrl(png(header, chunk('IDAT', [1, 2, 3]), end, drawing, end))),
        /does not contain an editable diagram/);
    // Bytes that follow a complete diagram are not read, and the file is passed on whole.
    const trailed = png(header, drawing, chunk('IDAT', [1, 2, 3]), end, chunk('tEXt', text('Comment\0later')), [0, 0, 0]);
    assert.deepEqual(editableBytes(dataUrl(trailed)), trailed);
});

test('anything that is not a PNG data URL is refused', () => {
    assert.throws(() => editableBytes(dataUrl(new Uint8Array(64))), /Invalid diagram PNG/);
    assert.throws(() => editableBytes(dataUrl(png(header).subarray(0, 32))), /Invalid diagram PNG/);
    for (const value of [undefined, null, {}, '', 'https://site.example/plan.png', 'data:image/jpeg;base64,AAAA', dataUrl(png(header, end)).slice(1)])
        assert.throws(() => editableBytes(value), /Expected an editable PNG/);
});

test('messages are read only from the editor frame and its origin', () => {
    const frame = {}, origin = 'https://embed.diagrams.net', data = '{"event":"init"}';
    assert.deepEqual(readMessage({source:frame, origin, data}, frame, origin), {event:'init'});
    assert.equal(readMessage({source:{}, origin, data}, frame, origin), undefined);
    assert.equal(readMessage({source:frame, origin:'https://embed.diagrams.net.evil.example', data}, frame, origin), undefined);
    assert.equal(readMessage({source:frame, origin:'null', data}, frame, origin), undefined);
    // Before the frame exists, nothing is the editor: not even a message that names no source.
    assert.equal(readMessage({source:undefined, origin, data}, undefined, origin), undefined);
    assert.equal(readMessage({source:null, origin, data}, null, origin), undefined);
    // draw.io sends JSON text. Other scripts on the page post objects and plain words.
    assert.equal(readMessage({source:frame, origin, data:{event:'init'}}, frame, origin), undefined);
    assert.equal(readMessage({source:frame, origin, data:'ready'}, frame, origin), undefined);
});

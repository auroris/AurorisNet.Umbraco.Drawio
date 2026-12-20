import {test} from 'node:test';
import assert from 'node:assert/strict';
import {createMediaApi} from '../../src/wwwroot/App_Plugins/AurorisNet.Drawio/compatibility/umbraco-media-api.js';

const diagramFolderId = 'e32695fb-72a2-477f-8f64-fa80cba2fe14';

const files = {png:'png-upload', source:'source-upload', svg:'svg-upload', map:'{"links":[]}'};
const values = [
    ['umbracoFile', 'Umbraco.ImageCropper', {temporaryFileId:files.png}],
    ['drawioSource', 'Umbraco.UploadField', {temporaryFileId:files.source}],
    ['drawioSvg', 'Umbraco.UploadField', {temporaryFileId:files.svg}],
    ['drawioMap', 'Umbraco.TextArea', files.map]
].map(([alias, editorAlias, value]) => ({alias, editorAlias, culture:null, segment:null, value}));

function fixture(major) {
    const calls = [];
    const folder = {id:diagramFolderId, mediaType:{id:'f38bd2d7-65d0-48e6-95dc-87ce06ec2d3d'},
        variants:[{name:'Site plans'}], parent:{id:'another-folder'}, isTrashed:false};
    const media = {values:[{alias:'umbracoFile', value:{src:'/media/test/diagram.png'}},
        {alias:'drawioSource',value:{src:'/media/src/diagram.drawio'}},
        {alias:'drawioSvg',value:'/media/svg/diagram.svg'}], variants:[{name:'Plan'}], parent:{id:'folder'}};
    const services = {
        MediaService:{
            getMediaById:async value => {
                calls.push(['read',value]);
                return {response:{ok:true},data:value.path.id === diagramFolderId ? folder : media};
            },
            postMedia:async value => { calls.push(['create',value]); return {response:{ok:true}}; },
            putMediaById:async value => { calls.push(['update',value]); return {response:{ok:true}}; }
        },
        TemporaryFileService:{postTemporaryFile:async value => { calls.push(['upload',value]); return {response:{ok:true}}; }},
        MediaDetailRepository:class {
            constructor(host) { calls.push(['previewHost',host]); }
            async requestByUnique(key) { calls.push(['preview',key]); return {data:media}; }
        }
    };
    return {api:createMediaApi(major,'host',services,diagramFolderId), calls, media, services, folder};
}

// Each supported CMS major gets the whole contract, whichever adapter class serves it.
for (const major of [17, 18]) {
    test(`Umbraco ${major} reads, previews and normalizes original media files`, async () => {
        const {api,calls,media} = fixture(major);
        for (const value of [{src:'/media/test/diagram.png'}, '{"src":"/media/test/diagram.png"}', '/media/test/diagram.png']) {
            media.values[0].value = value;
            assert.deepEqual(await api.readMedia('image'), {url:'/media/test/diagram.png',sourceUrl:'/media/src/diagram.drawio',svgUrl:'/media/svg/diagram.svg',name:'Plan',parent:'folder'});
            assert.equal((await api.readPreview('image')).url, '/media/test/diagram.png');
        }
        assert.deepEqual(calls[0], ['read',{path:{id:'image'}}]);
        assert.equal(calls.filter(([method]) => method === 'previewHost').length, 1);
        media.values = [];
        assert.equal((await api.readMedia('image')).url, undefined);
    });

    test(`Umbraco ${major} uploads and creates through the authenticated media API contract`, async () => {
        const {api,calls} = fixture(major);
        const file = new Blob(['diagram'],{type:'image/png'});
        const temporaryFileId = await api.upload(file);
        assert.deepEqual(calls[0], ['upload',{body:{Id:temporaryFileId,File:file}}]);
        await api.createDiagram({id:'image',files,parent:'folder',name:'Plan'});
        assert.deepEqual(calls[1], ['create',{body:{id:'image',parent:{id:'folder'},mediaType:{id:api.diagramTypeIds[0]},
            variants:[{name:'Plan',culture:null,segment:null}],
            values}}]);
        await api.createDiagram({id:'new-image',files,name:'About us'});
        assert.deepEqual(calls[2], ['read',{path:{id:diagramFolderId}}]);
        assert.deepEqual(calls[3][1].body.parent,{id:diagramFolderId});
        assert.equal(calls.at(-1)[1].body.variants[0].name,'About us');
        const previous = [{key:'picker-key',mediaKey:'old-image'}];
        assert.deepEqual(api.pickMedia('image',previous),[{key:'picker-key',mediaKey:'image'}]);
        assert.equal(api.mediaKey(api.pickMedia('image')), 'image');
        assert.equal(api.mediaKey({mediaKey:'image'}), 'image');
    });

    test(`on Umbraco ${major} one edit replaces all files, clears obsolete links and retains other media properties`, async () => {
        const {api,media,calls} = fixture(major);
        const cropper = {src:'/media/test/plan.png', focalPoint:{left:0.2,top:0.8}, crops:[]};
        media.values = [{alias:'umbracoFile',editorAlias:'Umbraco.ImageCropper',value:JSON.stringify(cropper)},
            {alias:'altText',culture:'en-US',value:'A plan'}, ...media.values.slice(1)];
        media.variants = [{name:'Plan (1)',culture:'en-US',segment:null,updateDate:'2026-01-02'}];
        await api.updateDiagram('image',{...files, map:null});
        assert.deepEqual(calls,[['read',{path:{id:'image'}}],['update',{path:{id:'image'},body:{
            variants:[{name:'Plan (1)',culture:'en-US',segment:null}],
            values:[{...values[0],value:{...cropper,temporaryFileId:files.png}}, media.values[1],
                {...values[1], value:{src:'/media/src/diagram.drawio',temporaryFileId:files.source}},
                {...values[2], value:{src:'/media/svg/diagram.svg',temporaryFileId:files.svg}}, {...values[3], value:null}]
        }}]]);
    });

    test(`on Umbraco ${major} the preview address changes with the media item's update date`, async () => {
        const {api,media} = fixture(major);
        media.variants = [{name:'Plan',updateDate:'2026-01-02T03:04:05Z'}];
        globalThis.document = {baseURI:'https://site.example/umbraco/section/content'};
        try {
            const preview = await api.readPreview('image');
            assert.equal(preview.url, 'https://site.example/media/test/diagram.png?rnd=2026-01-02T03%3A04%3A05Z');
            assert.equal(preview.svgUrl, 'https://site.example/media/svg/diagram.svg?rnd=2026-01-02T03%3A04%3A05Z');
            assert.equal(preview.sourceUrl, '/media/src/diagram.drawio');
            // A diagram saved again shows its new image, which the browser would otherwise take from its cache.
            media.variants[0].updateDate = '2026-02-03T00:00:00Z';
            assert.equal((await api.readPreview('image')).url, 'https://site.example/media/test/diagram.png?rnd=2026-02-03T00%3A00%3A00Z');
            media.values = [media.values[0]];
            assert.equal((await api.readPreview('image')).svgUrl, undefined);
        } finally { delete globalThis.document; }
    });
}

test('media failures are reported to the editor', async () => {
    const {api,services} = fixture(18);
    services.MediaService.putMediaById = async () => ({response:{ok:false}});
    await assert.rejects(api.updateDiagram('image',files), /could not update/);
    services.MediaService.getMediaById = async () => ({response:{ok:false,status:403}});
    services.MediaService.postMedia = async () => ({response:{ok:false}});
    services.TemporaryFileService.postTemporaryFile = async () => ({error:{status:413}});
    await assert.rejects(api.readMedia('image'), /Cannot read/);
    await assert.rejects(api.upload(new Blob()), /could not upload/);
    await assert.rejects(api.createDiagram({id:'image',files}), /could not create the diagram media/);
    services.MediaService.getMediaById = async () => ({response:{ok:false,status:500}});
    await assert.rejects(api.createDiagram({id:'image',files}), /could not read the diagram upload folder/);
});

for (const state of ['missing','forbidden','trashed','wrong media type']) {
    test(`a ${state} upload folder sends the new diagram to the root`, async () => {
        const {api, folder, services, calls} = fixture(18);
        if (state === 'missing' || state === 'forbidden') {
            services.MediaService.getMediaById = async ({path}) => {
                assert.equal(path.id, diagramFolderId);
                return {response:{ok:false,status:state === 'missing' ? 404 : 403}};
            };
        } else if (state === 'trashed') folder.isTrashed = true;
        else folder.mediaType.id = 'file-type';
        await api.createDiagram({id:'new-image',files,name:'   '});
        const image = calls.at(-1)[1].body;
        assert.equal(image.parent,null);
        assert.equal(image.mediaType.id,api.diagramTypeIds[0]);
        assert.equal(image.variants[0].name,'diagram');
    });
}

test('unsupported CMS versions never silently select another adapter', () => {
    for (const major of [16,19,undefined,'17']) assert.throws(() => createMediaApi(major,null,{}), /no tested media adapter/);
});

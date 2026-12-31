// Run from the project root with node scripts/stalcraft.js <extracted EXBO database>.
const fs = require('fs');
const root = process.argv[2], dir = root + '/ru/';
const read = file => JSON.parse(fs.readFileSync(dir+'items/'+file));
const items = [];
for(const path of fs.readdirSync(dir+'items',{recursive:true})){
    const file = path.replaceAll('\\','/');
    if(!/^(containers|backpacks|supply\/(food|drink|medicine)|armor\/(combat|combined|scientist|clothes)|artefact)\/.*\.json$/.test(file)||file.includes('_variants'))continue;
    const a=read(file), name=a.name.lines.ru;
    const type=file.startsWith('armor')?0:file.startsWith('artefact')?2:file.startsWith('supply')?3:1;
    const icon=fs.readFileSync(dir+'icons/'+file.replace('.json','.png')).toString('base64');
    const field = key => a.infoBlocks.flatMap(x=>x.elements||[]).find(e=>e.key?.lines.ru===key)?.value.lines.ru||'';
    const item={id:a.id,name,type,rank:field('Ранг'),group:field('Класс'),purpose:field('Назначение'),duration:'',priority:0,icon,stats:{},capacity:0,shield:0,eff:100,bullet:[],compat:''};
    for(const b of a.infoBlocks){
        if(b.title?.lines?.ru==='Совместимые контейнеры')item.compat=b.text?.lines?.ru||'';
        for(const e of b.elements||[]){
            const n=e.name?.lines?.ru;
            if(!n||e.type!==(type===2?'range':'numeric'))continue;
            if(type===3){
                if(n==='Время действия')item.duration=e.formatted.value.ru;
                if(n==='Приоритет эффекта')item.priority=e.value;
                if(!e.name.key.startsWith('stalker.artefact_properties.factor.'))continue;
            }
            if(['Вес','Прочность','Макс. прочность','Срабатывает при','Снижает урон на','Перезарядка','Заряда за активацию'].includes(n))continue;
            if(n==='Вместимость')item.capacity=e.value;
            else if(n==='Внутренняя защита')item.shield=e.value;
            else if(n==='Эффективность')item.eff=e.value;
            else {
                const value=type===2?(Math.abs(e.min)>Math.abs(e.max)?e.min:e.max):e.value;
                item.stats[n]={value,percent:e.formatted.value.ru.includes('%'),bad:e.formatted.valueColor==='C15252'};
            }
        }
    }
    if(type===0)for(let level=1;level<=15;level++){
        const variant=a.category+'/_variants/'+a.id+'/'+level+'.json';
        if(!fs.existsSync(dir+'items/'+variant))break;
        const line=read(variant).infoBlocks.flatMap(b=>b.elements||[]).find(e=>e.name?.lines.ru==='Пулестойкость');
        if(!line)break;
        item.bullet.push(line.value);
    }
    if(type===3&&(!Object.keys(item.stats).length||!item.purpose))continue;
    if(type===1&&(!item.capacity||item.capacity>7))throw Error(file);
    items.push(item);
}
const data={source:'Adapted from EXBO-Studio/stalcraft-database, RU. Item data and icons © EXBO.',license:fs.readFileSync(root+'/LICENSE','utf8'),items};
fs.writeFileSync('assets/stalcraft.json',JSON.stringify(data));
console.log([0,1,2,3].map(t=>items.filter(i=>i.type===t).length),new Set(items.map(i=>i.id)).size,items.filter(i=>i.bullet.length===15).length,items.find(i=>i.name==='Спираль').stats);
